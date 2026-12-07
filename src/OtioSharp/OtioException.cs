namespace OtioSharp;

/// <summary>Raised when the native OpenTimelineIO core reports an error.</summary>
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

    /// <summary>The native error code. Core errors are 1000 plus the core outcome.</summary>
    public int Code { get; }
}
