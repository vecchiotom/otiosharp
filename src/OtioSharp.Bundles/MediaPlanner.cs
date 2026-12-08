// Derived from the OpenTimelineIO file_bundle_utils module, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Security.Cryptography;

namespace OtioSharp.Bundles;

internal sealed record PlannedMedia(string EntryName, string SourcePath, long Length, FileIdentity? Identity, string[]? Roots, Action<string>? BeforeOpen)
{
    internal FileStream? Open() => NoFollowFile.OpenRead(SourcePath, Roots, BeforeOpen, Identity, out _);
}

internal sealed class MediaPlan
{
    internal MediaPlan(OtioObject result, IReadOnlyList<PlannedMedia> media, int replaced)
    {
        Result = result;
        Media = media;
        Replaced = replaced;
    }

    internal OtioObject Result { get; }

    internal IReadOnlyList<PlannedMedia> Media { get; }

    internal int Replaced { get; }

    internal long TotalBytes => Media.Sum(item => item.Length);
}

internal static class MediaPlanner
{
    private const string AllMissingReason = "AllMissing specified as the MediaReferencePolicy";
    private const string NotFileSchemeReason = "target_url is not a file scheme url (start with url:)";
    private const string NotAFileReason = "target_url target is not a file or does not exist";

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal static IReadOnlyList<Clip> ClipsOf(OtioObject root) => root switch
    {
        Timeline timeline => timeline.FindClips(),
        Composition composition => composition.FindClips(),
        SerializableCollection collection => collection.FindClips(),
        Clip clip => [clip],
        _ => throw new ArgumentException("A bundle holds a Timeline, a composition, a SerializableCollection or a Clip.", nameof(root)),
    };

    internal static MediaPlan Plan(OtioObject input, BundleWriteOptions options)
    {
        var result = input.Clone();
        var baseDirectory = Path.GetFullPath(options.MediaBaseDirectory ?? Directory.GetCurrentDirectory());
        var roots = options.MediaRoots?.Select(Path.GetFullPath).ToArray();
        var canonicalRoots = roots?.Select(NoFollowFile.CanonicalRoot).ToArray();
        var references = new Dictionary<string, List<ExternalReference>>(PathComparer);
        var invalid = new HashSet<string>(PathComparer);
        var identities = new Dictionary<string, FileIdentity?>(PathComparer);
        var replaced = 0;

        foreach (var clip in ClipsOf(result))
        {
            var map = clip.MediaReferences;
            foreach (var key in map.Keys.ToList())
            {
                var reference = map[key];
                if (options.MediaPolicy == MediaReferencePolicy.AllMissing)
                {
                    map[key] = ToMissing(reference, AllMissingReason);
                    replaced++;
                    continue;
                }

                if (reference is not ExternalReference external)
                {
                    continue;
                }

                var url = external.TargetUrl;
                if (!MediaUrls.TryResolveLocal(url, baseDirectory, out var target, out var reason))
                {
                    if (options.MediaPolicy == MediaReferencePolicy.ErrorIfNotFile)
                    {
                        throw new NotAFileOnDiskException($"The bundle adapters only work with media reference target_url attributes that begin with 'file:' or are relative paths. Got a target_url of: '{EntryNames.Printable(url)}'");
                    }

                    map[key] = ToMissing(reference, NotFileSchemeReason);
                    replaced++;
                    continue;
                }

                if (!references.ContainsKey(target) && !invalid.Contains(target))
                {
                    if (roots is null && !options.AllowAnyLocalFile)
                    {
                        throw new BundleMediaOutsideRootException($"MediaRoots is not set, so '{EntryNames.Printable(target)}' is not copied. Set MediaRoots, or AllowAnyLocalFile for timelines you trust.");
                    }

                    CheckSource(target, roots);
                    using var probe = NoFollowFile.OpenRead(target, canonicalRoots, options.BeforeOpen, null, out var identity);
                    if (probe is null)
                    {
                        invalid.Add(target);
                    }
                    else
                    {
                        identities[target] = identity;
                    }
                }

                if (invalid.Contains(target))
                {
                    if (options.MediaPolicy == MediaReferencePolicy.ErrorIfNotFile)
                    {
                        throw new NotAFileOnDiskException($"Not a file on disk: {EntryNames.Printable(target)}");
                    }

                    map[key] = ToMissing(reference, NotAFileReason);
                    replaced++;
                    continue;
                }

                if (!references.TryGetValue(target, out var list))
                {
                    list = [];
                    references[target] = list;
                }

                list.Add(external);
            }
        }

        var media = Arrange(references, options, canonicalRoots, identities);
        CheckLimits(media, options.Limits);
        foreach (var item in media)
        {
            var url = OtioBundle.MediaDirectoryName + "/" + EntryNames.Escape(item.Entry.EntryName[(OtioBundle.MediaDirectoryName.Length + 1)..]);
            foreach (var reference in item.References)
            {
                reference.TargetUrl = url;
            }
        }

        return new MediaPlan(result, media.Select(item => item.Entry).ToList(), replaced);
    }

    internal static MissingReference ToMissing(MediaReference original, string reason)
    {
        var missing = new MissingReference { Name = original.Name };
        if (original.AvailableRange is { } range)
        {
            missing.AvailableRange = range;
        }

        foreach (var entry in original.Metadata)
        {
            missing.Metadata[entry.Key] = entry.Value;
        }

        missing.Metadata["missing_reference_because"] = reason;
        if (original is ExternalReference external)
        {
            missing.Metadata["original_target_url"] = external.TargetUrl;
        }

        return missing;
    }

    private sealed record Arranged(PlannedMedia Entry, List<ExternalReference> References);

    private static List<Arranged> Arrange(Dictionary<string, List<ExternalReference>> references, BundleWriteOptions options, string[]? roots, Dictionary<string, FileIdentity?> identities)
    {
        var sources = references.Keys.Select(path => new { Path = path, Length = new FileInfo(path).Length, Name = EntryNames.ValidateFileName(System.IO.Path.GetFileName(path)) }).ToList();
        CheckBeforeHashing(sources.Select(source => source.Length).ToList(), options);
        var canonical = options.DeduplicateIdenticalFiles ? Canonical(sources.Select(source => (source.Path, source.Length)).ToList(), options, roots, identities) : new Dictionary<string, string>(PathComparer);
        var representatives = new List<(string Path, long Length, string Name, List<ExternalReference> References)>();
        var indexByPath = new Dictionary<string, int>(PathComparer);
        var sourceByPath = new Dictionary<string, (string Path, long Length, string Name)>(PathComparer);
        foreach (var candidate in sources)
        {
            sourceByPath.TryAdd(candidate.Path, (candidate.Path, candidate.Length, candidate.Name));
        }

        foreach (var source in sources)
        {
            var path = canonical.GetValueOrDefault(source.Path, source.Path);
            if (indexByPath.TryGetValue(path, out var index))
            {
                representatives[index].References.AddRange(references[source.Path]);
                continue;
            }

            indexByPath[path] = representatives.Count;
            var origin = sourceByPath[path];
            representatives.Add((path, origin.Length, origin.Name, [.. references[source.Path]]));
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        var arranged = new List<Arranged>();
        foreach (var (path, length, name, list) in representatives)
        {
            var chosen = name;
            if (!used.Add(EntryNames.Key(chosen)))
            {
                if (options.NameCollisions == NameCollisionPolicy.Error)
                {
                    throw new BundleNameCollisionException($"The bundle adapters require that media files have unique basenames. '{EntryNames.Printable(path)}' collides with another file named '{EntryNames.Printable(name)}'.");
                }

                chosen = Renamed(name, used);
            }

            arranged.Add(new Arranged(new PlannedMedia(OtioBundle.MediaDirectoryName + "/" + chosen, path, length, identities[path], roots, options.BeforeOpen), list));
        }

        return arranged;
    }

    private static void CheckBeforeHashing(List<long> lengths, BundleWriteOptions options)
    {
        var limits = options.Limits;
        var oversize = lengths.FirstOrDefault(length => length > limits.MaxEntryBytes);
        if (oversize > 0)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxEntryBytes), $"A media file is {oversize} bytes; the limit is {limits.MaxEntryBytes}.");
        }

        var kept = options.DeduplicateIdenticalFiles ? lengths.Distinct().ToList() : lengths;
        if (kept.Count + 2L > limits.MaxEntries)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxEntries), $"The bundle would hold at least {kept.Count + 2L} entries; the limit is {limits.MaxEntries}.");
        }

        long total = 0;
        foreach (var length in kept)
        {
            total += length;
            if (total > limits.MaxTotalBytes)
            {
                throw new BundleLimitException(nameof(BundleLimits.MaxTotalBytes), $"The media is larger than {limits.MaxTotalBytes} bytes.");
            }
        }
    }

    private static string Renamed(string name, HashSet<string> used)
    {
        var dot = name.LastIndexOf('.');
        var stem = dot > 0 ? name[..dot] : name;
        var extension = dot > 0 ? name[dot..] : string.Empty;
        for (var counter = 2; counter < 1_000_000; counter++)
        {
            var candidate = $"{stem}-{counter}{extension}";
            if (used.Add(EntryNames.Key(candidate)))
            {
                return EntryNames.ValidateFileName(candidate);
            }
        }

        throw new BundleNameCollisionException("No free name was found for a media file: " + EntryNames.Printable(name));
    }

    private static Dictionary<string, string> Canonical(List<(string Path, long Length)> sources, BundleWriteOptions options, string[]? roots, Dictionary<string, FileIdentity?> identities)
    {
        var map = new Dictionary<string, string>(PathComparer);
        foreach (var group in sources.GroupBy(source => source.Length).Where(group => group.Count() > 1))
        {
            var byHash = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var source in group)
            {
                var hash = Convert.ToHexString(HashOf(source.Path, options, roots, identities[source.Path]));
                if (byHash.TryGetValue(hash, out var first))
                {
                    map[source.Path] = first;
                }
                else
                {
                    byHash[hash] = source.Path;
                }
            }
        }

        return map;
    }

    private static byte[] HashOf(string path, BundleWriteOptions options, string[]? roots, FileIdentity? identity)
    {
        using var stream = NoFollowFile.OpenRead(path, roots, options.BeforeOpen, identity, out _)
            ?? throw new NotAFileOnDiskException($"The media file '{EntryNames.Printable(path)}' changed while it was being checked.");
        return SHA256.HashData(stream);
    }

    private static void CheckLimits(List<Arranged> media, BundleLimits limits)
    {
        if (media.Count + 2L > limits.MaxEntries)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxEntries), $"The bundle would hold {media.Count + 2L} entries; the limit is {limits.MaxEntries}.");
        }

        long total = 0;
        foreach (var item in media)
        {
            if (item.Entry.Length > limits.MaxEntryBytes)
            {
                throw new BundleLimitException(nameof(BundleLimits.MaxEntryBytes), $"'{EntryNames.Printable(item.Entry.SourcePath)}' is larger than {limits.MaxEntryBytes} bytes.");
            }

            try
            {
                total = checked(total + item.Entry.Length);
            }
            catch (OverflowException error)
            {
                throw new BundleLimitException(nameof(BundleLimits.MaxTotalBytes), "The media is larger than the total size limit.", error);
            }

            if (total > limits.MaxTotalBytes)
            {
                throw new BundleLimitException(nameof(BundleLimits.MaxTotalBytes), $"The media is larger than {limits.MaxTotalBytes} bytes.");
            }
        }
    }

    private static void CheckSource(string target, string[]? roots)
    {
        if (roots is not null)
        {
            var root = roots.FirstOrDefault(candidate => IsBelow(candidate, target))
                ?? throw new BundleMediaOutsideRootException($"The media file '{EntryNames.Printable(target)}' is outside the allowed media roots.");
            ThrowIfLinkBetween(root, target);
        }

        if (LinkCheck.IsLink(target))
        {
            throw new BundleLinkException($"The media file '{EntryNames.Printable(target)}' is a symbolic link, which is never followed.");
        }
    }

    private static bool IsBelow(string root, string path)
    {
        var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static void ThrowIfLinkBetween(string root, string target)
    {
        var current = Path.GetDirectoryName(target);
        while (current is not null && current.Length > root.Length)
        {
            if (LinkCheck.IsLink(current))
            {
                throw new BundleLinkException($"The media path '{EntryNames.Printable(target)}' goes through a symbolic link, which is never followed.");
            }

            current = Path.GetDirectoryName(current);
        }
    }
}
