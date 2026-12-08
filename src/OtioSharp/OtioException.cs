namespace OtioSharp;

/// <summary>Raised when the native OpenTimelineIO core reports an error, and when a managed check of this library refuses its input before or after the native call.</summary>
public sealed class OtioException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="code">The native error code, exposed as <see cref="Code"/>.</param>
    /// <param name="message">The message reported by the native core.</param>
    public OtioException(int code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>The error code. 1 is a bad argument (a null or invalid input), 2 out of memory, 3 an unknown native failure, 4 a key the object does not support, 5 an insert that would create a cycle, 6 a value out of range (for example a number that does not fit 32 bits). 1000 plus the core outcome is an error reported by the OpenTimelineIO core. 7 is nesting too deep (also malformed metadata JSON, and cyclic or too deeply nested metadata writes). 8 is a document that is too large. 9 is a document with too many OTIO objects (also an object tree walked more than 1,000,000 nodes, or 300,000 when comparing, by a write, clone or search), 10 OTIO objects nested too deeply, 11 too many JSON values and 12 too much parse work (see <see cref="OtioReadOptions"/>), also object trees nested too deeply to write or clone (7). 13 is a document that uses object references (an OTIO_REF_ID key), which are refused. 14 is a native file read of something other than a regular file. 1005 is text that is not valid UTF-8 or holds a NUL character. 1007 is a file that cannot be opened. -1 is a native library whose ABI version does not match.</summary>
    public int Code { get; }
}
