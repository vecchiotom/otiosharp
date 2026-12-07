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

    /// <summary>The error code. Core errors are 1000 plus the core outcome. Managed checks use 7 (nesting too deep, also malformed metadata JSON and cyclic or too deep metadata writes), 8 (document too large), 1005 (invalid UTF-8 or NUL character), 1007 (file cannot be opened) and -1 (the native library's ABI version does not match).</summary>
    public int Code { get; }
}
