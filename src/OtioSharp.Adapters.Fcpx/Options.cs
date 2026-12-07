// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Adapters.Fcpx;

/// <summary>What to do with FCPXML elements that the upstream adapter does not read (transitions, filters, titles, retimes, collections and so on).</summary>
public enum FcpxUnsupportedElements
{
    /// <summary>Throw <see cref="FcpxUnsupportedException"/> naming the first such element. The default.</summary>
    Refuse = 0,

    /// <summary>Skip them as the upstream adapter does, and list the skipped element names (at most 1000, then one summary entry) in the report returned by the read overloads that take an <c>out</c> parameter.</summary>
    Drop = 1,
}

/// <summary>Options for reading FCPXML. Immutable; <see cref="Default"/> is a shared read-only instance. Every limit is checked before the memory it protects is spent.</summary>
public sealed record FcpxReadOptions
{
    private static readonly FcpxReadOptions SharedDefault = new();

    /// <summary>The default options.</summary>
    public static FcpxReadOptions Default => SharedDefault;

    /// <summary>What to do with elements upstream does not read. Default <see cref="FcpxUnsupportedElements.Refuse"/>.</summary>
    public FcpxUnsupportedElements UnsupportedElements { get; init; } = FcpxUnsupportedElements.Refuse;

    /// <summary>The largest input accepted, in bytes of UTF-8. Larger input throws <see cref="FcpxLimitException"/> before it is loaded. Default 64 MiB.</summary>
    public long MaxBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>The deepest element nesting accepted. Default 256.</summary>
    public int MaxDepth { get; init; } = 256;

    /// <summary>The most elements accepted. Default 1,000,000.</summary>
    public int MaxElements { get; init; } = 1_000_000;

    /// <summary>The most attributes accepted in the whole document. Default 1,000,000.</summary>
    public int MaxAttributes { get; init; } = 1_000_000;

    /// <summary>The most attributes accepted on one element. Default 256.</summary>
    public int MaxAttributesPerElement { get; init; } = 256;

    /// <summary>The longest attribute value accepted, in characters. Default 65,536.</summary>
    public int MaxAttributeLength { get; init; } = 64 * 1024;

    /// <summary>The longest text content of one element accepted, in characters. Default 65,536.</summary>
    public int MaxTextLength { get; init; } = 64 * 1024;

    /// <summary>The most distinct element and attribute names (namespace and local name pairs) accepted. Each distinct name is stored once and shared by every use. Default 10,000.</summary>
    public int MaxDistinctNames { get; init; } = 10_000;

    /// <summary>The longest element or attribute name accepted, in characters. Default 256.</summary>
    public int MaxNameLength { get; init; } = 256;

    /// <summary>The most OtioSharp objects (clips, gaps, stacks, tracks, markers) built from one document. Stops compound clips that reference each other from multiplying. Default 1,000,000.</summary>
    public int MaxObjects { get; init; } = 1_000_000;

    /// <summary>The total work allowed for one read, counted in visited elements, metadata entries and built objects, with every repeat visit charged again. Stops a small document that references one large asset or compound clip many times. Default 20,000,000.</summary>
    public long MaxWork { get; init; } = 20_000_000;

    /// <summary>The total characters copied into OtioSharp objects (URLs, names, metadata, marker values), counted again for every reference that copies them. Default 134,217,728.</summary>
    public long MaxCopiedChars { get; init; } = 128L * 1024 * 1024;

    /// <summary>The deepest nesting of compound clips (ref-clip inside media inside ref-clip). Default 64.</summary>
    public int MaxCompoundDepth { get; init; } = 64;

    /// <summary>The largest frame count accepted for any time value, in either direction. Default 1,000,000,000,000.</summary>
    public long MaxFrames { get; init; } = 1_000_000_000_000L;

    /// <summary>The highest integer frame rate accepted from a frameDuration. Default 100,000.</summary>
    public int MaxFrameRate { get; init; } = 100_000;

    internal void Validate()
    {
        Positive(MaxBytes, nameof(MaxBytes));
        Positive(MaxDepth, nameof(MaxDepth));
        Positive(MaxElements, nameof(MaxElements));
        Positive(MaxAttributes, nameof(MaxAttributes));
        Positive(MaxAttributesPerElement, nameof(MaxAttributesPerElement));
        Positive(MaxAttributeLength, nameof(MaxAttributeLength));
        Positive(MaxTextLength, nameof(MaxTextLength));
        Positive(MaxNameLength, nameof(MaxNameLength));
        Positive(MaxDistinctNames, nameof(MaxDistinctNames));
        Positive(MaxObjects, nameof(MaxObjects));
        Positive(MaxCompoundDepth, nameof(MaxCompoundDepth));
        Positive(MaxWork, nameof(MaxWork));
        Positive(MaxCopiedChars, nameof(MaxCopiedChars));
        if (MaxBytes > 1L << 30)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxBytes), MaxBytes, "MaxBytes cannot exceed 1 GiB.");
        }
        Positive(MaxFrames, nameof(MaxFrames));
        Positive(MaxFrameRate, nameof(MaxFrameRate));
        if (!Enum.IsDefined(UnsupportedElements))
        {
            throw new ArgumentOutOfRangeException(nameof(UnsupportedElements), UnsupportedElements, "Unknown value.");
        }
    }

    private static void Positive(long value, string name)
    {
        if (value <= 0)
        {
            throw new ArgumentOutOfRangeException(name, value, "The limit must be positive.");
        }
    }
}

/// <summary>Options for writing FCPXML. Immutable; <see cref="Default"/> is a shared read-only instance.</summary>
public sealed record FcpxWriteOptions
{
    private static readonly FcpxWriteOptions SharedDefault = new();

    /// <summary>The default options.</summary>
    public static FcpxWriteOptions Default => SharedDefault;

    /// <summary>The event name used when several timelines are written and the container has no name. Upstream uses today's date as month-day-year; null keeps that.</summary>
    public string? DefaultEventName { get; init; }

    /// <summary>The most items (clips, gaps, stacks, markers) written. Default 1,000,000.</summary>
    public int MaxItems { get; init; } = 1_000_000;

    /// <summary>The deepest nesting of stacks written as compound clips. Default 64.</summary>
    public int MaxNesting { get; init; } = 64;

    /// <summary>The longest name, URL, metadata key or metadata value written, in characters. Default 1,048,576.</summary>
    public int MaxStringLength { get; init; } = 1 << 20;

    /// <summary>The largest magnitude of a time value written, in frames. Default 1,000,000,000,000.</summary>
    public long MaxFrames { get; init; } = 1_000_000_000_000L;

    internal void Validate()
    {
        if (MaxItems <= 0 || MaxNesting <= 0 || MaxStringLength <= 0 || MaxFrames <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxItems), "Every limit must be positive.");
        }
    }
}
