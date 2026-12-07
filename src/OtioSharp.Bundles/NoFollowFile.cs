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

        return OpenUnix(path, roots, expected, out identity);
    }

    private static FileStream? OpenUnix(string path, string[]? roots, FileIdentity? expected, out FileIdentity? identity)
    {
        identity = null;
        var layout = StatLayout.Value;
        var pathStat = new byte[512];
        if (Lstat(path, pathStat) != 0)
        {
            var missing = Marshal.GetLastPInvokeError();
            if (missing == ErrnoNoEntry)
            {
                return null;
            }

            throw new IOException($"The media file '{EntryNames.Printable(path)}' could not be inspected (errno {missing}).");
        }

        var pathType = layout.ReadMode(pathStat) & 0xF000;
        if (pathType == 0xA000)
        {
            throw new BundleLinkException($"The media file '{EntryNames.Printable(path)}' is a symbolic link, which is never followed.");
        }

        if (pathType != 0x8000)
        {
            return null;
        }

        var descriptor = UnixOpen(path, UnixNoFollowFlag.Value | layout.BaseFlags);
        if (descriptor < 0)
        {
            var error = Marshal.GetLastPInvokeError();
            if (error == ErrnoNoEntry)
            {
                return null;
            }

            if (error == (OperatingSystem.IsMacOS() ? ErrnoMacLoop : ErrnoLinuxLoop))
            {
                throw new BundleLinkException($"The media file '{EntryNames.Printable(path)}' is a symbolic link, which is never followed.");
            }

            throw new IOException($"The media file '{EntryNames.Printable(path)}' could not be opened (errno {error}).");
        }

        var handle = new SafeFileHandle((IntPtr)descriptor, true);
        try
        {
            var buffer = new byte[512];
            if (Fstat(descriptor, buffer) != 0)
            {
                throw new IOException($"The media file '{EntryNames.Printable(path)}' could not be inspected.");
            }

            var mode = layout.ReadMode(buffer);
            if ((mode & 0xF000) != 0x8000)
            {
                handle.Dispose();
                return null;
            }

            if (roots is not null)
            {
                var final = UnixFinalPath(descriptor);
                if (!roots.Any(root => IsBelow(root, final)))
                {
                    throw new BundleMediaOutsideRootException($"The media file '{EntryNames.Printable(path)}' is outside the allowed media roots.");
                }
            }

            var found = new FileIdentity(layout.ReadDevice(buffer), layout.ReadInode(buffer));
            if (expected is { } wanted && wanted != found)
            {
                throw new NotAFileOnDiskException($"The media file '{EntryNames.Printable(path)}' changed after it was checked.");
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

    private static string UnixFinalPath(int descriptor)
    {
        if (OperatingSystem.IsLinux())
        {
            return File.ResolveLinkTarget("/proc/self/fd/" + descriptor, false)?.FullName
                ?? throw new IOException("The final path of a media file could not be determined.");
        }

        var buffer = new byte[1024];
        if (FcntlImport.Value(descriptor, 50, 0, 0, 0, 0, 0, 0, buffer) != 0)
        {
            throw new IOException("The final path of a media file could not be determined.");
        }

        return System.Text.Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0));
    }

    private sealed record StatLayoutInfo(int BaseFlags, Func<byte[], int> ReadMode, Func<byte[], long> ReadDevice, Func<byte[], long> ReadInode);

    private static readonly Lazy<StatLayoutInfo> StatLayout = new(() =>
    {
        var arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
        var x64 = RuntimeInformation.ProcessArchitecture == Architecture.X64;
        if (OperatingSystem.IsLinux() && (arm || x64))
        {
            var modeOffset = arm ? 16 : 24;
            return new StatLayoutInfo(0x800 | 0x80000, buffer => BitConverter.ToInt32(buffer, modeOffset), buffer => BitConverter.ToInt64(buffer, 0), buffer => BitConverter.ToInt64(buffer, 8));
        }

        if (OperatingSystem.IsMacOS() && arm)
        {
            return new StatLayoutInfo(0x4 | 0x1000000, buffer => BitConverter.ToUInt16(buffer, 4), buffer => BitConverter.ToInt32(buffer, 0), buffer => BitConverter.ToInt64(buffer, 8));
        }

        throw new BundleLinkException("This platform cannot check media files by handle, so media cannot be copied safely.");
    });

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr RealPathFunction([MarshalAs(UnmanagedType.LPUTF8Str)] string path, [Out] byte[] resolved);

    private static readonly Lazy<RealPathFunction> RealPathImport = new(() => Import<RealPathFunction>("realpath"));

    internal static string CanonicalRoot(string root)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsRootFinalPath(Path.GetFullPath(root));
        }

        return RealPath(root);
    }

    private static string WindowsRootFinalPath(string full)
    {
        var raw = CreateFileW(full, 0x80, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        using var handle = new SafeFileHandle(raw, true);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info) || (info.FileAttributes & 0x10) == 0)
        {
            throw new BundleMediaOutsideRootException($"The media root '{EntryNames.Printable(full)}' cannot be resolved.");
        }

        return Path.TrimEndingDirectorySeparator(FinalPath(handle));
    }

    private static string RealPath(string path)
    {
        var buffer = new byte[4097];
        return RealPathImport.Value(path, buffer) == IntPtr.Zero
            ? throw new BundleMediaOutsideRootException($"The media root '{EntryNames.Printable(path)}' cannot be resolved.")
            : System.Text.Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0));
    }

    private static bool IsBelow(string root, string path) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static int FindUnixNoFollowFlag()
    {
        var baseFlags = StatLayout.Value.BaseFlags;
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
                var viaLink = UnixOpen(link, candidate | baseFlags);
                if (viaLink >= 0)
                {
                    UnixClose(viaLink);
                    continue;
                }

                var viaFile = UnixOpen(file, candidate | baseFlags);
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

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, SetLastError = true)]
    private delegate int OpenFunction([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CloseFunction(int descriptor);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, SetLastError = true)]
    private delegate int FstatFunction(int descriptor, [Out] byte[] buffer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int FcntlFunction(int descriptor, int command, long a2, long a3, long a4, long a5, long a6, long a7, [Out] byte[] buffer);

    private static T Import<T>(string name)
        where T : Delegate
    {
        if (!NativeLibrary.TryGetExport(NativeLibrary.GetMainProgramHandle(), name, out var export)
            && !NativeLibrary.TryGetExport(NativeLibrary.Load(OperatingSystem.IsMacOS() ? "libSystem.dylib" : "libc", typeof(NoFollowFile).Assembly, null), name, out export))
        {
            throw new BundleLinkException($"This platform does not provide '{name}', so media cannot be copied safely.");
        }

        return Marshal.GetDelegateForFunctionPointer<T>(export);
    }

    private static readonly Lazy<OpenFunction> OpenImport = new(() => Import<OpenFunction>("open"));
    private static readonly Lazy<CloseFunction> CloseImport = new(() => Import<CloseFunction>("close"));
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, SetLastError = true)]
    private delegate int VersionedFstatFunction(int version, int descriptor, [Out] byte[] buffer);

    private static readonly Lazy<Func<int, byte[], int>> FstatImport = new(() =>
    {
        if (NativeLibrary.TryGetExport(NativeLibrary.GetMainProgramHandle(), "fstat", out var plain))
        {
            var direct = Marshal.GetDelegateForFunctionPointer<FstatFunction>(plain);
            return (descriptor, buffer) => direct(descriptor, buffer);
        }

        var versioned = Import<VersionedFstatFunction>("__fxstat");
        var version = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? 1 : 0;
        return (descriptor, buffer) => versioned(version, descriptor, buffer);
    });

    private static int Fstat(int descriptor, byte[] buffer) => FstatImport.Value(descriptor, buffer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, SetLastError = true)]
    private delegate int LstatFunction([MarshalAs(UnmanagedType.LPUTF8Str)] string path, [Out] byte[] buffer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl, SetLastError = true)]
    private delegate int VersionedLstatFunction(int version, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, [Out] byte[] buffer);

    private static readonly Lazy<Func<string, byte[], int>> LstatImport = new(() =>
    {
        if (NativeLibrary.TryGetExport(NativeLibrary.GetMainProgramHandle(), "lstat", out var plain))
        {
            var direct = Marshal.GetDelegateForFunctionPointer<LstatFunction>(plain);
            return (path, buffer) => direct(path, buffer);
        }

        var versioned = Import<VersionedLstatFunction>("__lxstat");
        var version = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? 1 : 0;
        return (path, buffer) => versioned(version, path, buffer);
    });

    private static int Lstat(string path, byte[] buffer) => LstatImport.Value(path, buffer);
    private static readonly Lazy<FcntlFunction> FcntlImport = new(() => Import<FcntlFunction>("fcntl"));

    private static int UnixOpen(string path, int flags) => OpenImport.Value(path, flags);

    private static void UnixClose(int descriptor) => CloseImport.Value(descriptor);

    private static FileStream? OpenWindows(string path, string[]? roots, FileIdentity? expected, out FileIdentity? identity)
    {
        identity = null;
        if (EntryNames.IsReservedDeviceName(Path.GetFileName(path)))
        {
            throw new BundleUnsafePathException($"Unsafe media path '{EntryNames.Printable(path)}': it names a Windows device.");
        }

        var raw = CreateFileW(path, 0x80000000, 1, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
        var handle = new SafeFileHandle(raw, true);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            if (error is 2 or 3 || (error == 5 && Directory.Exists(path)))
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
            if (roots is not null)
            {
                var final = FinalPath(handle);
                if (!roots.Any(root => final.StartsWith(Path.TrimEndingDirectorySeparator(root) + "\\", StringComparison.OrdinalIgnoreCase)))
                {
                    throw new BundleMediaOutsideRootException($"The media file '{EntryNames.Printable(path)}' is outside the allowed media roots.");
                }
            }

            if (expected is { } wanted && wanted != found)
            {
                throw new NotAFileOnDiskException($"The media file '{EntryNames.Printable(path)}' changed after it was checked.");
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
        if (length >= buffer.Length && length < 32768)
        {
            buffer = new char[length + 1];
            length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        }

        if (length == 0 || length >= buffer.Length)
        {
            throw new IOException("The final path of a media file could not be determined.");
        }

        var text = new string(buffer, 0, (int)length);
        return text.StartsWith(@"\\?\", StringComparison.Ordinal) ? text[4..] : text;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public uint CreationTimeLow;
        public uint CreationTimeHigh;
        public uint LastAccessTimeLow;
        public uint LastAccessTimeHigh;
        public uint LastWriteTimeLow;
        public uint LastWriteTimeHigh;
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
