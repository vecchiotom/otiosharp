// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Adapters.Cmx3600;

/// <summary>The comment style written for media references. It mirrors the upstream <c>style</c> argument.</summary>
public enum Cmx3600Style
{
    /// <summary>"* FROM CLIP:" comments (upstream "avid", the default).</summary>
    Avid = 0,

    /// <summary>"* FROM FILE:" comments (upstream "nucoda").</summary>
    Nucoda = 1,

    /// <summary>No FROM comment; the reel is AX and the clip is named after the media file (upstream "premiere").</summary>
    Premiere = 2,
}

/// <summary>Maps between <see cref="Cmx3600Style"/> and the upstream style names.</summary>
public static class Cmx3600Styles
{
    /// <summary>Parses "avid", "nucoda" or "premiere"; any other name throws <see cref="EdlNotSupportedException"/>.</summary>
    public static Cmx3600Style Parse(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name switch
        {
            "avid" => Cmx3600Style.Avid,
            "nucoda" => Cmx3600Style.Nucoda,
            "premiere" => Cmx3600Style.Premiere,
            _ => throw new EdlNotSupportedException($"The EDL style '{name}' is not supported."),
        };
    }

    /// <summary>The upstream name of a style; an undefined value throws <see cref="EdlNotSupportedException"/>.</summary>
    public static string Name(Cmx3600Style style) => style switch
    {
        Cmx3600Style.Avid => "avid",
        Cmx3600Style.Nucoda => "nucoda",
        Cmx3600Style.Premiere => "premiere",
        _ => throw new EdlNotSupportedException($"The EDL style '{(int)style}' is not supported."),
    };
}

/// <summary>What the reader does with bytes that are not valid text.</summary>
public enum EdlInvalidBytes
{
    /// <summary>Refuse the input with <see cref="EdlParseException"/> and <see cref="EdlLimit.InvalidText"/> (the default).</summary>
    Refuse = 0,

    /// <summary>Replace each invalid sequence with U+FFFD. Distinct names can then collapse into one.</summary>
    Replace = 1,
}

/// <summary>Options for reading an EDL. Names follow the upstream adapter arguments.</summary>
public sealed record Cmx3600ReadOptions
{
    /// <summary>The frame rate of the EDL, which carries none itself. Default 24.</summary>
    public double Rate { get; init; } = 24;

    /// <summary>When true, record timecode that overlaps or disagrees with the source duration is repaired instead of raising <see cref="EdlParseException"/>.</summary>
    public bool IgnoreTimecodeMismatch { get; init; }

    /// <summary>The largest input accepted, in bytes of UTF-8. Larger input throws <see cref="EdlParseException"/> before it is split into lines. Default 64 MiB.</summary>
    public long MaxBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>The largest number of event lines accepted. More events throw <see cref="EdlParseException"/>. Default 1,000,000.</summary>
    public int MaxEvents { get; init; } = 1_000_000;

    /// <summary>The largest number of comment lines accepted in the whole EDL, counting every line between events (locators included). More comment lines throw <see cref="EdlParseException"/> with <see cref="EdlLimit.MaxCommentLines"/>. Default 1,000,000.</summary>
    public int MaxCommentLines { get; init; } = 1_000_000;

    /// <summary>The largest number of comment lines accepted for one event (the two events of a SPLIT share one group of comments). More comment lines throw <see cref="EdlParseException"/> with <see cref="EdlLimit.MaxCommentLinesPerEvent"/>. Locator lines count as comment lines. Default 100,000.</summary>
    public int MaxCommentLinesPerEvent { get; init; } = 100_000;

    /// <summary>The largest number of markers the read may create in total, counting the copies made for every track of a multi-track channel code such as AA/V and for each event of a SPLIT. More markers throw <see cref="EdlParseException"/> with <see cref="EdlLimit.MaxMarkers"/>. Default 250,000.</summary>
    public int MaxMarkers { get; init; } = 250_000;

    /// <summary>The largest number of locator (LOC) lines accepted for one event. More locators throw <see cref="EdlParseException"/> with <see cref="EdlLimit.MaxMarkersPerEvent"/>. Default 10,000.</summary>
    public int MaxMarkersPerEvent { get; init; } = 10_000;

    /// <summary>What to do with bytes that are not valid UTF-8 (or UTF-16 or UTF-32 when a byte order mark selects them), and with unpaired surrogates in a string. Default <see cref="EdlInvalidBytes.Refuse"/>.</summary>
    public EdlInvalidBytes InvalidBytes { get; init; } = EdlInvalidBytes.Refuse;

    /// <summary>The work budget of the read: the largest number of native objects (clips, references, gaps, transitions, tracks, markers, effects), metadata dictionaries and metadata entries the read may create, counting every copy made for multi-track channel codes and SPLIT events; long names, URLs and comments count one more unit per 256 characters. More throw <see cref="EdlParseException"/> with <see cref="EdlLimit.MaxObjects"/>. Default 2,000,000.</summary>
    public long MaxObjects { get; init; } = 2_000_000;
}

/// <summary>Options for writing an EDL. Names follow the upstream adapter arguments.</summary>
public sealed record Cmx3600WriteOptions
{
    /// <summary>The frame rate of the timecode written. When null, zero or negative, the rate of the first track's duration is used.</summary>
    public double? Rate { get; init; }

    /// <summary>The comment style. Default <see cref="Cmx3600Style.Avid"/>.</summary>
    public Cmx3600Style Style { get; init; } = Cmx3600Style.Avid;

    /// <summary>The reel name width, truncating and padding names. Null or 0 keeps full names (upstream reelname_len). Default 8.</summary>
    public int? ReelNameLength { get; init; } = 8;

    /// <summary>The largest number of children the track to write may hold. More throw <see cref="EdlNotSupportedException"/>. Default 1,000,000.</summary>
    public int MaxEvents { get; init; } = 1_000_000;

    /// <summary>The largest number of children of the track to write that may take the slow path, which walks the track once per event. A track takes it when its children mix rates or are not clips, gaps and transitions. More children throw <see cref="EdlNotSupportedException"/>. Default 2,000.</summary>
    public int MaxFallbackChildren { get; init; } = 2_000;
}
