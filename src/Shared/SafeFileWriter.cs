using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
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
        Action<string>? beforeModeRead = null,
        Action<string>? afterCreate = null)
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
                afterCreate?.Invoke(temporary);
                write(stream);
                stream.Flush(true);
                if (!OperatingSystem.IsWindows())
                {
                    beforeModeRead?.Invoke(fullPath);
                    File.SetUnixFileMode(stream.SafeFileHandle, ReplacementMode(fullPath));
                }
            }

            if (new FileInfo(temporary).LinkTarget is not null)
            {
                throw new IOException("The temporary file was replaced by a link while it was written.");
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
            temporary = Path.Combine(directory, temporaryNames?.Invoke(attempt) ?? RandomName());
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

    private static string RandomName() =>
        "." + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant() + ".tmp";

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

    internal enum UnixFamily
    {
        Linux,
        MacOS,
        Other,
    }

    internal readonly record struct OpenFlags(int NoFollow, int NonBlock, int CloseOnExec)
    {
        internal int All => NoFollow | NonBlock | CloseOnExec;
    }

    internal static OpenFlags? OpenFlagsFor(UnixFamily family, Architecture architecture) => (family, architecture) switch
    {
        (UnixFamily.Linux, Architecture.X64) => new OpenFlags(0x20000, 0x800, 0x80000),
        (UnixFamily.Linux, Architecture.Arm64) => new OpenFlags(0x8000, 0x800, 0x80000),
        (UnixFamily.MacOS, Architecture.Arm64) => new OpenFlags(0x100, 0x4, 0x1000000),
        _ => null,
    };

    private static UnixFamily CurrentFamily() =>
        OperatingSystem.IsLinux() ? UnixFamily.Linux : OperatingSystem.IsMacOS() ? UnixFamily.MacOS : UnixFamily.Other;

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
            return probe.CanSeek && !Directory.Exists(path) ? File.GetUnixFileMode(handle) & Ceiling : OwnerOnly;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or EntryPointNotFoundException or DllNotFoundException or BadImageFormatException)
        {
            return OwnerOnly;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int OpenFunction([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    private static readonly Lazy<OpenFunction?> OpenImport = new(ImportOpen);

    internal static int OpenNoFollow(string path)
    {
        var flags = OpenFlagsFor(CurrentFamily(), RuntimeInformation.ProcessArchitecture);
        var open = flags is null ? null : OpenImport.Value;
        return open is null ? -1 : open(path, flags!.Value.All);
    }

    private static OpenFunction? ImportOpen()
    {
        try
        {
            if (NativeLibrary.TryGetExport(NativeLibrary.GetMainProgramHandle(), "open", out var export))
            {
                return Marshal.GetDelegateForFunctionPointer<OpenFunction>(export);
            }

            foreach (var name in LibraryNames())
            {
                if (NativeLibrary.TryLoad(name, out var library) && NativeLibrary.TryGetExport(library, "open", out export))
                {
                    return Marshal.GetDelegateForFunctionPointer<OpenFunction>(export);
                }
            }
        }
        catch (Exception error) when (error is EntryPointNotFoundException or DllNotFoundException or BadImageFormatException or ArgumentException)
        {
        }

        return null;
    }

    private static string[] LibraryNames() => CurrentFamily() switch
    {
        UnixFamily.MacOS => ["libSystem.dylib"],
        UnixFamily.Linux when RuntimeInformation.ProcessArchitecture == Architecture.Arm64 => ["libc.so.6", "libc.musl-aarch64.so.1"],
        UnixFamily.Linux => ["libc.so.6", "libc.musl-x86_64.so.1"],
        _ => [],
    };
}
