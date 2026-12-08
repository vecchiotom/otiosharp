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

/// <summary>Options for reading FCPXML. Immutable; <see cref="Default"/> is a shared read-only instance. Each limit is checked while the document is read, and the size limit is checked before the text is loaded when the size is known up front. The work and copy limits (<see cref="MaxWork"/>, <see cref="MaxCopiedChars"/>) are counted as the conversion runs, and <see cref="MaxBytes"/> on a stream that cannot seek is enforced while reading, so some memory is spent before they trigger.</summary>
public sealed record FcpxReadOptions
{
    private static readonly FcpxReadOptions SharedDefault = new();

    /// <summary>The default options.</summary>
    public static FcpxReadOptions Default => SharedDefault;

    /// <summary>What to do with elements upstream does not read. Default <see cref="FcpxUnsupportedElements.Refuse"/>.</summary>
    public FcpxUnsupportedElements UnsupportedElements { get; init; } = FcpxUnsupportedElements.Refuse;

    /// <summary>Read frame rates and times exactly. A frameDuration of 1001/30000s gives the rate 30000/1001 (stored as the double 30000.0/1001), times are kept as exact frame counts instead of being truncated at an integer rate, and offsets in different formats are compared in seconds, so no spurious gaps appear. Default false, which reads as upstream does (29.97 reads as 29).</summary>
    public bool ExactRates { get; init; }

    /// <summary>The largest input accepted, in bytes of UTF-8. Default 64 MiB. Larger input throws <see cref="FcpxLimitException"/> with code <c>input-too-large</c>: before it is loaded for text and for seekable streams, and while it is read for other streams. Must be between 1 and 1 GiB, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public long MaxBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>The deepest element nesting accepted. Default 256. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>too-deep</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxDepth { get; init; } = 256;

    /// <summary>The most elements accepted. Default 1,000,000. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>too-many-elements</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxElements { get; init; } = 1_000_000;

    /// <summary>The most attributes accepted in the whole document, namespace declarations included. Default 3,000,000: real Final Cut exports hold about 2.1 to 2.3 million attributes per 64 MiB, so a 64 MiB export fits, and a larger count is refused before it is stored. Raise it together with <see cref="MaxBytes"/> only for denser documents. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>too-many-attributes</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxAttributes { get; init; } = 3_000_000;

    /// <summary>The most attributes accepted on one element. Default 256. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>too-many-attributes</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxAttributesPerElement { get; init; } = 256;

    /// <summary>The longest attribute value accepted, in characters. Default 65,536. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>attribute-too-long</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxAttributeLength { get; init; } = 64 * 1024;

    /// <summary>The longest text content of one element accepted, in characters. Default 65,536. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>text-too-long</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxTextLength { get; init; } = 64 * 1024;

    /// <summary>The most distinct element and attribute names (namespace and local name pairs) accepted. Each distinct name is stored once and shared by every use. Default 10,000. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>too-many-names</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxDistinctNames { get; init; } = 10_000;

    /// <summary>The longest element or attribute name accepted, in characters. Default 256. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>name-too-long</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxNameLength { get; init; } = 256;

    /// <summary>The most OtioSharp objects (clips, gaps, stacks, tracks, markers) built from one document. Stops compound clips that reference each other from multiplying. Default 1,000,000. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>too-many-objects</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxObjects { get; init; } = 1_000_000;

    /// <summary>The total work allowed for one read, counted in visited elements, metadata entries and built objects, with every repeat visit charged again. Stops a small document that references one large asset or compound clip many times. Default 20,000,000. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>work-limit-exceeded</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public long MaxWork { get; init; } = 20_000_000;

    /// <summary>The total characters copied into OtioSharp objects (URLs, names, metadata, marker values), counted again for every reference that copies them. Default 134,217,728. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>copy-limit-exceeded</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public long MaxCopiedChars { get; init; } = 128L * 1024 * 1024;

    /// <summary>The deepest nesting of compound clips (ref-clip inside media inside ref-clip). Default 64. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>compound-too-deep</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxCompoundDepth { get; init; } = 64;

    /// <summary>The largest frame count accepted for any time value, in either direction, including a gap computed in exact mode. Default 1,000,000,000,000. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>number-out-of-range</c>. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public long MaxFrames { get; init; } = 1_000_000_000_000L;

    /// <summary>The highest integer frame rate accepted from a frameDuration. Default 100,000. A frameDuration giving a rate outside 1 to this value throws <see cref="FcpxParseException"/> with code <c>invalid-frame-duration</c>, not a limit exception. Must be positive, otherwise the read throws <see cref="ArgumentOutOfRangeException"/>.</summary>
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

    /// <summary>Write the exact NTSC rates 24000/1001, 30000/1001, 60000/1001 and 120000/1001 (a rate within a relative 1e-9 of them), as the frameDuration 1001/24000s, 1001/30000s, 1001/60000s and 1001/120000s, with frame counts written as exact rationals of seconds. Default false: such rates are refused with <c>unsupported-frame-rate</c>, as before. The legacy values 23.98, 29.97 and 59.94 are accepted in both modes.</summary>
    public bool ExactRates { get; init; }

    /// <summary>The event name used when several timelines are written and the container has no name. Upstream uses today's date as month-day-year; null keeps that.</summary>
    public string? DefaultEventName { get; init; }

    /// <summary>The most items (clips, gaps, stacks, markers) written. Default 1,000,000. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>too-many-items</c>. Must be positive, otherwise the write throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxItems { get; init; } = 1_000_000;

    /// <summary>The deepest nesting of stacks written as compound clips. Default 64. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>nesting-too-deep</c>. Must be positive, otherwise the write throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxNesting { get; init; } = 64;

    /// <summary>The longest name, URL, metadata key or metadata value written, in characters. Default 1,048,576. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>value-too-long</c>. Must be positive, otherwise the write throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public int MaxStringLength { get; init; } = 1 << 20;

    /// <summary>The largest magnitude of a time value written, in frames and in seconds. Default 1,000,000,000,000. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>number-out-of-range</c>. Must be positive, otherwise the write throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public long MaxFrames { get; init; } = 1_000_000_000_000L;

    /// <summary>The total work allowed for one write, counted in written items, descendants visited, parent-chain steps, the size of every stack whose duration is computed, one unit per 64 characters written, and, one unit per hundred children for each range looked up natively, which happens for a track with more than 16 distinct frame rates and for an item very close to the boundary of its track's source range. Stops a timeline that is cheap to build but costly to write. Default 10,000,000. Exceeding it throws <see cref="FcpxLimitException"/> with code <c>work-limit-exceeded</c>. Must be positive, otherwise the write throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public long MaxWork { get; init; } = 10_000_000;

    /// <summary>The most characters the written document may hold, counted as the element tree is built: every element name, attribute name, attribute value and text, once for each time it is written (an item inside a compound clip is written again at every level above it). Default 67,108,864 (64 Mi). Exceeding it throws <see cref="FcpxLimitException"/> with code <c>output-limit-exceeded</c>; the limit is checked on an early estimate while the tree is built and again on the characters actually written, including entities, markup and indentation. Must be positive, otherwise the write throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public long MaxOutputChars { get; init; } = 64L * 1024 * 1024;

    internal void Validate()
    {
        if (MaxItems <= 0 || MaxWork <= 0 || MaxOutputChars <= 0 || MaxNesting <= 0 || MaxStringLength <= 0 || MaxFrames <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxItems), "Every limit must be positive.");
        }
    }
}
