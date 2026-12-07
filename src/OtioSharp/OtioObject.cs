using System.Runtime.InteropServices;

namespace OtioSharp;

/// <summary>A retained handle to a deserialized OpenTimelineIO object.</summary>
public sealed class OtioObject : SafeHandle
{
    private OtioObject()
        : base(IntPtr.Zero, true)
    {
    }

    public override bool IsInvalid => handle == IntPtr.Zero;

    /// <summary>The OpenTimelineIO core version the native library was built against.</summary>
    public static string NativeVersion => Marshal.PtrToStringUTF8(NativeMethods.Version()) ?? string.Empty;

    /// <summary>Reads an .otio file.</summary>
    public static unsafe OtioObject ReadFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        NativeError error = default;
        return Wrap(NativeMethods.ReadFile(path, &error), error);
    }

    /// <summary>Parses an .otio JSON document.</summary>
    public static unsafe OtioObject ReadString(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        NativeError error = default;
        return Wrap(NativeMethods.ReadString(json, &error), error);
    }

    /// <summary>Serializes the object to OTIO JSON.</summary>
    public unsafe string ToJson(int indent = 4)
    {
        var added = false;
        DangerousAddRef(ref added);
        try
        {
            NativeError error = default;
            var text = NativeMethods.WriteString(handle, indent, &error);
            if (text == IntPtr.Zero)
            {
                throw new OtioException(error.Code, error.GetMessage());
            }

            try
            {
                return Marshal.PtrToStringUTF8(text) ?? string.Empty;
            }
            finally
            {
                NativeMethods.StringFree(text);
            }
        }
        finally
        {
            if (added)
            {
                DangerousRelease();
            }
        }
    }

    protected override bool ReleaseHandle()
    {
        NativeMethods.Release(handle);
        return true;
    }

    private static OtioObject Wrap(IntPtr native, NativeError error)
    {
        if (native == IntPtr.Zero)
        {
            throw new OtioException(error.Code, error.GetMessage());
        }

        var result = new OtioObject();
        result.SetHandle(native);
        return result;
    }
}
