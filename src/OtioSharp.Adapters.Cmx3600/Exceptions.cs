// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Adapters.Cmx3600;

/// <summary>The base type of every error the CMX 3600 adapter raises for its own reasons.</summary>
public abstract class EdlException : Exception
{
    private protected EdlException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>The EDL text is malformed or inconsistent (upstream EDLParseError), it exceeds a read limit, or a caller-supplied stream or reader could not be read: an <see cref="IOException"/>, <see cref="ObjectDisposedException"/> or <see cref="NotSupportedException"/> (a disposed stream, or one that cannot be read) is wrapped as this exception, with the original as the inner exception.</summary>
public sealed class EdlParseException : EdlException
{
    /// <summary>Creates the exception for the case where the EDL text is malformed.</summary>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public EdlParseException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>A timecode or frame number in the EDL is invalid for the rate in use (upstream raises ValueError from opentime).</summary>
public sealed class EdlTimecodeException : EdlException
{
    /// <summary>Creates the exception for the case where a timecode or frame number is invalid for the rate.</summary>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public EdlTimecodeException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>The timeline or the options cannot be expressed as a CMX 3600 EDL (upstream NotSupportedError).</summary>
public sealed class EdlNotSupportedException : EdlException
{
    /// <summary>Creates the exception for the case where the timeline or options cannot be expressed as an EDL.</summary>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public EdlNotSupportedException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
