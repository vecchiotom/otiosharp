using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace OtioSharp.Internal;

internal static class SafeFileWriter
{
    internal const int MaxTemporaryAttempts = 3;

    internal const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    internal const UnixFileMode Ceiling = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
        | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    internal static void Write(
        string path,
        Action<Stream> write,
        int bufferSize = 4096,
        Func<int, string>? temporaryNames = null,
        Action<string>? beforeModeRead = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(write);
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath) ?? throw new ArgumentException("The path has no directory.", nameof(path));
        var temporary = string.Empty;
        var stream = CreateTemporary(directory, bufferSize, temporaryNames, ref temporary);
        var moved = false;
        try
        {
            using (stream)
            {
                write(stream);
                stream.Flush(true);
            }

            if (!OperatingSystem.IsWindows())
            {
                beforeModeRead?.Invoke(fullPath);
                File.SetUnixFileMode(temporary, ReplacementMode(fullPath));
            }

            File.Move(temporary, fullPath, true);
            moved = true;
        }
        finally
        {
            if (!moved)
            {
                DeleteQuietly(temporary);
            }
        }
    }

    private static FileStream CreateTemporary(string directory, int bufferSize, Func<int, string>? temporaryNames, ref string temporary)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, BufferSize = bufferSize };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = OwnerOnly;
        }

        for (var attempt = 0; ; attempt++)
        {
            temporary = Path.Combine(directory, temporaryNames?.Invoke(attempt) ?? $".{Guid.NewGuid():N}.tmp");
            try
            {
                return new FileStream(temporary, options);
            }
            catch (IOException) when (attempt + 1 < MaxTemporaryAttempts && IsOccupied(temporary))
            {
            }
            catch
            {
                temporary = string.Empty;
                throw;
            }
        }
    }

    private static bool IsOccupied(string path) =>
        Path.Exists(path) || new FileInfo(path).LinkTarget is not null;

    private static void DeleteQuietly(string path)
    {
        if (path.Length == 0)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    [UnsupportedOSPlatform("windows")]
    internal static UnixFileMode ReplacementMode(string path)
    {
        try
        {
            var descriptor = OpenNoFollow(path);
            if (descriptor < 0)
            {
                return OwnerOnly;
            }

            using var handle = new SafeFileHandle((IntPtr)descriptor, true);
            using var probe = new FileStream(handle, FileAccess.Read, 1, false);
            return probe.CanSeek ? File.GetUnixFileMode(handle) & Ceiling : OwnerOnly;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or EntryPointNotFoundException or DllNotFoundException or BadImageFormatException)
        {
            return OwnerOnly;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int OpenFunction([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    private static readonly Lazy<OpenFunction> OpenImport = new(ImportOpen);

    private static int OpenNoFollow(string path) => OpenImport.Value(path, NoFollowOpenFlags());

    private static int NoFollowOpenFlags()
    {
        if (OperatingSystem.IsMacOS())
        {
            return 0x100 | 0x4 | 0x1000000;
        }

        var noFollow = RuntimeInformation.ProcessArchitecture is Architecture.Arm or Architecture.Arm64 ? 0x8000 : 0x20000;
        return noFollow | 0x800 | 0x80000;
    }

    private static OpenFunction ImportOpen()
    {
        if (!NativeLibrary.TryGetExport(NativeLibrary.GetMainProgramHandle(), "open", out var export)
            && !NativeLibrary.TryGetExport(NativeLibrary.Load(OperatingSystem.IsMacOS() ? "libSystem.dylib" : "libc.so.6", typeof(SafeFileWriter).Assembly, null), "open", out export))
        {
            throw new EntryPointNotFoundException("open");
        }

        return Marshal.GetDelegateForFunctionPointer<OpenFunction>(export);
    }
}
