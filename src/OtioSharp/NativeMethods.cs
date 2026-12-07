using System.Runtime.InteropServices;

namespace OtioSharp;

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NativeError
{
    internal const int MessageCapacity = 512;

    internal int Code;
    internal fixed byte Message[MessageCapacity];

    internal readonly string GetMessage()
    {
        fixed (byte* message = Message)
        {
            return Marshal.PtrToStringUTF8((IntPtr)message) ?? string.Empty;
        }
    }
}

internal static unsafe partial class NativeMethods
{
    private const string Library = NativeLibraryResolver.LibraryName;

    static NativeMethods()
    {
        NativeLibraryResolver.EnsureRegistered();
    }

    [LibraryImport(Library, EntryPoint = "otio_version")]
    internal static partial IntPtr Version();

    [LibraryImport(Library, EntryPoint = "otio_abi_version")]
    internal static partial int AbiVersion();

    [LibraryImport(Library, EntryPoint = "otio_read_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr ReadFile(string path, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_read_string", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr ReadString(string json, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_write_string")]
    internal static partial IntPtr WriteString(IntPtr handle, int indent, NativeError* error);

    [LibraryImport(Library, EntryPoint = "otio_string_free")]
    internal static partial void StringFree(IntPtr text);

    [LibraryImport(Library, EntryPoint = "otio_retain")]
    internal static partial IntPtr Retain(IntPtr handle);

    [LibraryImport(Library, EntryPoint = "otio_release")]
    internal static partial void Release(IntPtr handle);
}
