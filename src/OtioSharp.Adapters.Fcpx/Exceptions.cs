// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Adapters.Fcpx;

/// <summary>The base type of every error the FCPXML adapter raises for its own reasons. <see cref="Code"/> is a stable, machine-readable name for the reason.</summary>
public abstract class FcpxException : Exception
{
    private protected FcpxException(string code, string message, Exception? inner)
        : base(message, inner)
    {
        Code = code;
    }

    /// <summary>A stable kebab-case name for the reason, such as "dtd-refused" or "unsupported-element".</summary>
    public string Code { get; }
}

/// <summary>The FCPXML text is malformed, or refers to something it does not define (upstream: an uncaught Python error). Code <c>io-error</c> means the file could not be opened, or a caller-supplied stream could not be read (an <see cref="IOException"/>, <see cref="ObjectDisposedException"/> or <see cref="NotSupportedException"/> is wrapped, with the original as the inner exception).</summary>
public sealed class FcpxParseException : FcpxException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="code">The stable kebab-case reason, exposed as <see cref="FcpxException.Code"/>.</param>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public FcpxParseException(string code, string message, Exception? inner = null)
        : base(code, message, inner)
    {
    }
}

/// <summary>A configured limit was exceeded: input size, nesting depth, element or attribute counts, string lengths, object counts or number ranges.</summary>
public sealed class FcpxLimitException : FcpxException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="code">The stable kebab-case reason, exposed as <see cref="FcpxException.Code"/>.</param>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public FcpxLimitException(string code, string message, Exception? inner = null)
        : base(code, message, inner)
    {
    }
}

/// <summary>The input uses an XML feature that is refused outright because it is a vector for attacks: a DOCTYPE with an internal subset or external identifier (entities, external DTDs).</summary>
public sealed class FcpxSecurityException : FcpxException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="code">The stable kebab-case reason, exposed as <see cref="FcpxException.Code"/>.</param>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public FcpxSecurityException(string code, string message, Exception? inner = null)
        : base(code, message, inner)
    {
    }
}

/// <summary>The FCPXML or the timeline contains a construct this adapter does not model; upstream drops it silently or fails, this port names it and refuses.</summary>
public sealed class FcpxUnsupportedException : FcpxException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="code">The stable kebab-case reason, exposed as <see cref="FcpxException.Code"/>.</param>
    /// <param name="message">The message.</param>
    /// <param name="inner">The underlying error, or null.</param>
    public FcpxUnsupportedException(string code, string message, Exception? inner = null)
        : base(code, message, inner)
    {
    }
}
