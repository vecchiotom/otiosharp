using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace OtioSharp.Bundles;

internal readonly record struct FileIdentity(long Volume, long Index);

internal static class NoFollowFile
{
    private const int ErrnoNoEntry = 2;
    private const int ErrnoLinuxLoop = 40;
    private const int ErrnoMacLoop = 62;
    private static readonly Lazy<int> UnixNoFollowFlag = new(FindUnixNoFollowFlag);

    internal static FileStream? OpenRead(string path, string[]? roots, Action<string>? beforeOpen, FileIdentity? expected, out FileIdentity? identity)
    {
        beforeOpen?.Invoke(path);
        identity = null;
        if (OperatingSystem.IsWindows())
        {
            return OpenWindows(path, roots, expected, out identity);
        }

        return OpenUnix(path, roots);
    }

    private static FileStream? OpenUnix(string path, string[]? roots)
    {
        var flag = UnixNoFollowFlag.Value;
        var descriptor = UnixOpen(path, flag);
        if (descriptor < 0)
        {
            var error = Marshal.GetLastSystemError();
            if (error == ErrnoNoEntry)
            {
                return null;
            }

            if (error is ErrnoLinuxLoop or ErrnoMacLoop)
            {
                throw new BundleLinkException($"The media file '{EntryNames.Printable(path)}' is a symbolic link, which is never followed.");
            }

            throw new IOException($"The media file '{EntryNames.Printable(path)}' could not be opened (errno {error}).");
        }

        var handle = new SafeFileHandle((IntPtr)descriptor, true);
        try
        {
            if (roots is not null && OperatingSystem.IsLinux())
            {
                var final = File.ResolveLinkTarget("/proc/self/fd/" + descriptor, false)?.FullName;
                if (final is null || !roots.Any(root => IsBelow(root, final)))
                {
                    throw new BundleMediaOutsideRootException($"The media file '{EntryNames.Printable(path)}' is outside the allowed media roots.");
                }
            }

            var stream = new FileStream(handle, FileAccess.Read, 4096, false);
            try
            {
                stream.ReadByte();
                stream.Position = 0;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                stream.Dispose();
                return null;
            }

            return stream;
        }
        catch (UnauthorizedAccessException)
        {
            handle.Dispose();
            return null;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static bool IsBelow(string root, string path) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static int FindUnixNoFollowFlag()
    {
        var directory = Path.Combine(Path.GetTempPath(), "otio-nofollow-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var file = Path.Combine(directory, "f");
            var link = Path.Combine(directory, "l");
            File.WriteAllBytes(file, [1]);
            File.CreateSymbolicLink(link, file);
            var candidates = OperatingSystem.IsMacOS() ? new[] { 0x100 } : new[] { 0x20000, 0x8000 };
            foreach (var candidate in candidates)
            {
                var viaLink = UnixOpen(link, candidate);
                if (viaLink >= 0)
                {
                    UnixClose(viaLink);
                    continue;
                }

                var viaFile = UnixOpen(file, candidate);
                if (viaFile >= 0)
                {
                    UnixClose(viaFile);
                    return candidate;
                }
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }

        throw new BundleLinkException("This platform cannot open files without following links, so media cannot be copied safely.");
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int OpenFunction([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CloseFunction(int descriptor);

    private static readonly Lazy<OpenFunction> OpenImport = new(() => Marshal.GetDelegateForFunctionPointer<OpenFunction>(NativeLibrary.GetExport(NativeLibrary.GetMainProgramHandle(), "open")));
    private static readonly Lazy<CloseFunction> CloseImport = new(() => Marshal.GetDelegateForFunctionPointer<CloseFunction>(NativeLibrary.GetExport(NativeLibrary.GetMainProgramHandle(), "close")));

    private static int UnixOpen(string path, int noFollow) => OpenImport.Value(path, noFollow);

    private static void UnixClose(int descriptor) => CloseImport.Value(descriptor);

    private static FileStream? OpenWindows(string path, string[]? roots, FileIdentity? expected, out FileIdentity? identity)
    {
        identity = null;
        var raw = CreateFileW(path, 0x80000000, 1, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
        var handle = new SafeFileHandle(raw, true);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            if (error is 2 or 3)
            {
                return null;
            }

            throw new IOException($"The media file '{EntryNames.Printable(path)}' could not be opened (error {error}).");
        }

        try
        {
            if (!GetFileInformationByHandle(handle, out var info))
            {
                throw new IOException($"The media file '{EntryNames.Printable(path)}' could not be inspected.");
            }

            if ((info.FileAttributes & 0x400) != 0)
            {
                throw new BundleLinkException($"The media file '{EntryNames.Printable(path)}' is a symbolic link or reparse point, which is never followed.");
            }

            if ((info.FileAttributes & 0x10) != 0)
            {
                handle.Dispose();
                return null;
            }

            var found = new FileIdentity(info.VolumeSerialNumber, ((long)info.FileIndexHigh << 32) | info.FileIndexLow);
            if (expected is { } wanted && wanted != found)
            {
                throw new NotAFileOnDiskException($"The media file '{EntryNames.Printable(path)}' changed after it was checked.");
            }

            if (roots is not null)
            {
                var final = FinalPath(handle);
                if (!roots.Any(root => final.StartsWith(Path.TrimEndingDirectorySeparator(root) + "\\", StringComparison.OrdinalIgnoreCase)))
                {
                    throw new BundleMediaOutsideRootException($"The media file '{EntryNames.Printable(path)}' is outside the allowed media roots.");
                }
            }

            identity = found;
            return new FileStream(handle, FileAccess.Read, 4096, false);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static string FinalPath(SafeFileHandle handle)
    {
        var buffer = new char[1024];
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length)
        {
            throw new IOException("The final path of a media file could not be determined.");
        }

        var text = new string(buffer, 0, (int)length);
        return text.StartsWith(@"\\?\", StringComparison.Ordinal) ? text[4..] : text;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public long CreationTime;
        public long LastAccessTime;
        public long LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFileW(string fileName, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleFileInformation information);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, [Out] char[] path, uint length, uint flags);
}
