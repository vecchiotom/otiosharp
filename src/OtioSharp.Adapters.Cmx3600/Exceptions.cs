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

/// <summary>The EDL text is malformed or inconsistent (upstream EDLParseError).</summary>
public sealed class EdlParseException : EdlException
{
    public EdlParseException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>A timecode or frame number in the EDL is invalid for the rate in use (upstream raises ValueError from opentime).</summary>
public sealed class EdlTimecodeException : EdlException
{
    public EdlTimecodeException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>The timeline or the options cannot be expressed as a CMX 3600 EDL (upstream NotSupportedError).</summary>
public sealed class EdlNotSupportedException : EdlException
{
    public EdlNotSupportedException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}
