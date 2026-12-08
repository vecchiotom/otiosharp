// Derived from the OpenTimelineIO otioz and otiod adapters, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Bundles;

/// <summary>How media references are treated when a bundle is written. It mirrors upstream <c>MediaReferencePolicy</c>.</summary>
public enum MediaReferencePolicy
{
    /// <summary>A reference that is not an existing local file throws <see cref="NotAFileOnDiskException"/> (upstream ErrorIfNotFile, the default).</summary>
    ErrorIfNotFile = 0,

    /// <summary>A reference that is not an existing local file becomes a missing reference (upstream MissingIfNotFile).</summary>
    MissingIfNotFile = 1,

    /// <summary>Every media reference becomes a missing reference and no media is copied (upstream AllMissing).</summary>
    AllMissing = 2,
}

/// <summary>What happens when two different media files have the same file name.</summary>
public enum NameCollisionPolicy
{
    /// <summary>Throw <see cref="BundleNameCollisionException"/> (upstream behavior, the default).</summary>
    Error = 0,

    /// <summary>Keep the first file's name and add "-2", "-3" and so on before the extension of the others.</summary>
    Rename = 1,
}

/// <summary>Limits that protect against hostile archives and runaway media sets. The shared <see cref="Default"/> instance is immutable; derive another with <c>Default with { MaxEntries = 1000 }</c>.</summary>
public sealed record BundleLimits
{
    private static readonly BundleLimits SharedDefault = new();

    private readonly int maxEntries = 100_000;
    private readonly long maxEntryBytes = 64L * 1024 * 1024 * 1024;
    private readonly long maxTotalBytes = 256L * 1024 * 1024 * 1024;
    private readonly int maxCompressionRatio = 100;
    private readonly int maxEntryNameBytes = 1024;
    private readonly int maxPathDepth = 64;
    private readonly long maxTotalNameBytes = 16L * 1024 * 1024;

    /// <summary>The limits used when a call does not pass its own: 100,000 entries, 64 GiB per entry, 256 GiB in total, a compression ratio of 100, entry names of 1,024 bytes and 64 levels, and 16 MiB of entry names in total.</summary>
    public static BundleLimits Default => SharedDefault;

    /// <summary>The largest number of archive entries, or, when writing, media files plus 2 for the two fixed files (counted the same for an .otiod directory, which has one fixed file). Default 100,000; valid values 1 to 10,000,000, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. Exceeding it throws <see cref="BundleLimitException"/> whose <see cref="BundleLimitException.Limit"/> is "MaxEntries".</summary>
    public int MaxEntries
    {
        get => maxEntries;
        init => maxEntries = value is > 0 and <= 10_000_000
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxEntries), value, "MaxEntries must be between 1 and 10,000,000.");
    }

    /// <summary>The largest uncompressed size of one entry or one media file, in bytes. Default 64 GiB; must be positive, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. Exceeding it throws <see cref="BundleLimitException"/> whose <see cref="BundleLimitException.Limit"/> is "MaxEntryBytes".</summary>
    public long MaxEntryBytes
    {
        get => maxEntryBytes;
        init => maxEntryBytes = value > 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxEntryBytes), value, "MaxEntryBytes must be positive.");
    }

    /// <summary>The largest sum of uncompressed entry sizes, in bytes. Default 256 GiB; must be positive, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. Exceeding it throws <see cref="BundleLimitException"/> whose <see cref="BundleLimitException.Limit"/> is "MaxTotalBytes".</summary>
    public long MaxTotalBytes
    {
        get => maxTotalBytes;
        init => maxTotalBytes = value > 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxTotalBytes), value, "MaxTotalBytes must be positive.");
    }

    /// <summary>The largest ratio of uncompressed to compressed size accepted: for one entry of at least 256 bytes, and for the whole archive once it holds at least 1 MiB. Default 100; valid values 1 to 100,000, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. Exceeding it throws <see cref="BundleLimitException"/> whose <see cref="BundleLimitException.Limit"/> is "MaxCompressionRatio". It is checked when reading and extracting an .otioz archive, never when writing.</summary>
    public int MaxCompressionRatio
    {
        get => maxCompressionRatio;
        init => maxCompressionRatio = value is > 0 and <= 100_000
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxCompressionRatio), value, "MaxCompressionRatio must be between 1 and 100,000.");
    }

    /// <summary>The largest length of one archive entry name, in bytes as stored in the central directory. Default 1,024; valid values 1 to 65,535, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. Checked on the central directory before any entry is materialised when reading an .otioz archive. Exceeding it throws <see cref="BundleLimitException"/> whose <see cref="BundleLimitException.Limit"/> is "MaxEntryNameBytes".</summary>
    public int MaxEntryNameBytes
    {
        get => maxEntryNameBytes;
        init => maxEntryNameBytes = value is > 0 and <= 65_535
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxEntryNameBytes), value, "MaxEntryNameBytes must be between 1 and 65,535.");
    }

    /// <summary>The largest number of path levels in one archive entry name, so "media/a/b.mov" is 3 levels deep. Default 64; valid values 1 to 65,535, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. Checked on the central directory before any entry is materialised when reading an .otioz archive. Exceeding it throws <see cref="BundleLimitException"/> whose <see cref="BundleLimitException.Limit"/> is "MaxPathDepth".</summary>
    public int MaxPathDepth
    {
        get => maxPathDepth;
        init => maxPathDepth = value is > 0 and <= 65_535
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxPathDepth), value, "MaxPathDepth must be between 1 and 65,535.");
    }

    /// <summary>The largest sum of the lengths of all archive entry names, in bytes. Memory used for the names is proportional to this sum. Default 16 MiB; must be positive, otherwise the setter throws <see cref="ArgumentOutOfRangeException"/>. Checked on the central directory before any entry is materialised when reading an .otioz archive. Exceeding it throws <see cref="BundleLimitException"/> whose <see cref="BundleLimitException.Limit"/> is "MaxTotalNameBytes".</summary>
    public long MaxTotalNameBytes
    {
        get => maxTotalNameBytes;
        init => maxTotalNameBytes = value > 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MaxTotalNameBytes), value, "MaxTotalNameBytes must be positive.");
    }
}

/// <summary>Options for reading a bundle.</summary>
public sealed record BundleReadOptions
{
    private static readonly BundleReadOptions SharedDefault = new();

    /// <summary>The options used when a call does not pass its own.</summary>
    public static BundleReadOptions Default => SharedDefault;

    /// <summary>The archive limits. They apply to .otioz reading and extraction only; reading an .otiod directory does not use them. Default <see cref="BundleLimits.Default"/>.</summary>
    public BundleLimits Limits { get; init; } = BundleLimits.Default;

    /// <summary>The size and depth limits applied to content.otio. Default <see cref="OtioReadOptions.Default"/>.</summary>
    public OtioReadOptions ContentOptions { get; init; } = OtioReadOptions.Default;

    /// <summary>OTIOD only: rewrite the media references to absolute file URLs inside the bundle directory (upstream <c>absolute_media_reference_paths</c>). Default false.</summary>
    public bool AbsoluteMediaReferencePaths { get; init; }

    /// <summary>OTIOZ only: accept entries other than version.txt, content.otio and media/. They are validated like all others and extracted by <see cref="OtioBundle.ExtractOtioz"/>. Default false.</summary>
    public bool AllowUnexpectedEntries { get; init; }

    internal Action<string>? BeforeMove { get; init; }
}

/// <summary>Options for writing a bundle. Names follow the upstream adapter arguments.</summary>
public sealed record BundleWriteOptions
{
    private static readonly BundleWriteOptions SharedDefault = new();
    private IReadOnlyList<string>? mediaRoots;

    /// <summary>The options used when a call does not pass its own.</summary>
    public static BundleWriteOptions Default => SharedDefault;

    /// <summary>How media references are treated. Default <see cref="MediaReferencePolicy.ErrorIfNotFile"/>.</summary>
    public MediaReferencePolicy MediaPolicy { get; init; } = MediaReferencePolicy.ErrorIfNotFile;

    /// <summary>What happens when two different media files have the same name. Default <see cref="NameCollisionPolicy.Error"/>.</summary>
    public NameCollisionPolicy NameCollisions { get; init; } = NameCollisionPolicy.Error;

    /// <summary>When true (the default), media files with identical content are stored once and every reference points at that copy.</summary>
    public bool DeduplicateIdenticalFiles { get; init; } = true;

    /// <summary>OTIOZ only: replace an existing regular file at the destination. Directories are never replaced. Default false.</summary>
    public bool Overwrite { get; init; }

    /// <summary>The directory that relative media paths are resolved against. Default: the current directory, as upstream.</summary>
    public string? MediaBaseDirectory { get; init; }

    /// <summary>When set, only media files below one of these directories are copied; any other file throws <see cref="BundleMediaOutsideRootException"/>. Links below a root are refused, never followed. Roots are resolved once when the write is planned. Must be set for untrusted timelines. Default null, which requires <see cref="AllowAnyLocalFile"/>.</summary>
    public IReadOnlyList<string>? MediaRoots
    {
        get => mediaRoots;
        init => mediaRoots = value is null ? null : Array.AsReadOnly(value.ToArray());
    }

    /// <summary>When <see cref="MediaRoots"/> is null, a write throws <see cref="BundleMediaOutsideRootException"/> unless this is true, because a timeline can name any readable file. Set <see cref="MediaRoots"/> for every timeline you did not write yourself. Hard links inside a root are accepted on purpose. Default false.</summary>
    public bool AllowAnyLocalFile { get; init; }

    /// <summary>The limits applied to the media set when planning a write: the entry count (<see cref="BundleLimits.MaxEntries"/>) and the entry and total sizes. <see cref="BundleLimits.MaxCompressionRatio"/> is not checked on write. Default <see cref="BundleLimits.Default"/>.</summary>
    public BundleLimits Limits { get; init; } = BundleLimits.Default;

    internal Action<string>? BeforeOpen { get; init; }

    internal Action<string>? AfterTemporaryWritten { get; init; }

    /// <summary>When true, nothing is written and the result reports what would be written (upstream <c>dryrun</c>). Default false.</summary>
    public bool DryRun { get; init; }
}

/// <summary>What a write call stored, or would store when <see cref="BundleWriteOptions.DryRun"/> is set.</summary>
/// <param name="Path">The bundle path, or null for a dry run.</param>
/// <param name="MediaBytes">The total size of the media files in the bundle (upstream dryrun result).</param>
/// <param name="MediaEntries">The bundle-relative names of the media files, such as "media/shot.mov".</param>
/// <param name="ReplacedWithMissing">How many media references were replaced by missing references.</param>
public sealed record BundleWriteResult(string? Path, long MediaBytes, IReadOnlyList<string> MediaEntries, int ReplacedWithMissing);
