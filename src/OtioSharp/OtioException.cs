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

    /// <summary>The error code. 1 is a bad argument (a null or invalid input), 2 out of memory, 3 an unknown native failure, 4 a key the object does not support, 5 an insert that would create a cycle, 6 a value out of range (for example a number that does not fit 32 bits). 1000 plus the core outcome is an error reported by the OpenTimelineIO core. 7 (nesting too deep) and 8 (document too large) come from the native reader and the managed read checks; the managed checks also use (nesting too deep, also malformed metadata JSON and cyclic or too deep metadata writes), 8 (document too large), 1005 (invalid UTF-8 or NUL character), 1007 (file cannot be opened) and -1 (the native library's ABI version does not match).</summary>
    public int Code { get; }
}
