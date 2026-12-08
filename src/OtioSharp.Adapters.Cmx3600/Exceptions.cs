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

    /// <summary>Creates the exception for the case where a read limit was exceeded.</summary>
    /// <param name="message">The message.</param>
    /// <param name="limit">The limit that was exceeded.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public EdlParseException(string message, EdlLimit limit, Exception? inner = null)
        : base(message, inner)
    {
        Limit = limit;
    }

    /// <summary>The read limit that was exceeded, or <see cref="EdlLimit.None"/> when the text is malformed rather than too large.</summary>
    public EdlLimit Limit { get; }
}

/// <summary>The read limits of <see cref="Cmx3600ReadOptions"/>, reported by <see cref="EdlParseException.Limit"/>.</summary>
public enum EdlLimit
{
    /// <summary>The error is not a limit.</summary>
    None = 0,

    /// <summary>The input is larger than <see cref="Cmx3600ReadOptions.MaxBytes"/>.</summary>
    MaxBytes = 1,

    /// <summary>The EDL has more events than <see cref="Cmx3600ReadOptions.MaxEvents"/>.</summary>
    MaxEvents = 2,

    /// <summary>A line is longer than the fixed line length limit of 8,192 characters.</summary>
    MaxLineLength = 3,

    /// <summary>The EDL has more comment lines than <see cref="Cmx3600ReadOptions.MaxCommentLines"/>.</summary>
    MaxCommentLines = 4,

    /// <summary>An event has more comment lines than <see cref="Cmx3600ReadOptions.MaxCommentLinesPerEvent"/>.</summary>
    MaxCommentLinesPerEvent = 5,

    /// <summary>The EDL would create more markers than <see cref="Cmx3600ReadOptions.MaxMarkers"/>.</summary>
    MaxMarkers = 6,

    /// <summary>An event has more locator lines than <see cref="Cmx3600ReadOptions.MaxMarkersPerEvent"/>.</summary>
    MaxMarkersPerEvent = 7,

    /// <summary>The EDL would create more objects and metadata entries than <see cref="Cmx3600ReadOptions.MaxObjects"/>.</summary>
    MaxObjects = 8,

    /// <summary>The input holds bytes that are not valid UTF-8, or an unpaired surrogate, and <see cref="Cmx3600ReadOptions.InvalidBytes"/> is <see cref="EdlInvalidBytes.Refuse"/>.</summary>
    InvalidText = 9,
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
