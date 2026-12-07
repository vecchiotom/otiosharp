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
}
