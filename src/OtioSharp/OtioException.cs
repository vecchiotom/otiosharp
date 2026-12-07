namespace OtioSharp;

/// <summary>Raised when the native OpenTimelineIO core reports an error.</summary>
public sealed class OtioException : Exception
{
    public OtioException(int code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>The native error code. Core errors are 1000 plus the core outcome.</summary>
    public int Code { get; }
}
