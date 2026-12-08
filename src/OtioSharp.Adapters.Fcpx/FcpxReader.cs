// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Text;

namespace OtioSharp.Adapters.Fcpx;

internal sealed class FcpxReader
{
    private static readonly HashSet<string> ComposableElements = ["video", "audio", "ref-clip", "asset-clip"];

    private static readonly HashSet<string> KnownElements =
    [
        "fcpxml", "resources", "format", "asset", "media", "sequence", "spine", "clip", "asset-clip", "ref-clip", "gap",
        "video", "audio", "marker", "keyword", "note", "metadata", "md", "library", "event", "project",
    ];

    private const int MaxDroppedNames = 1000;

    private readonly XElem root;
    private readonly FcpxReadOptions options;
    private readonly Dictionary<string, XElem> assets = [];
    private readonly Dictionary<string, XElem> formats = [];
    private readonly Dictionary<string, XElem> media = [];
    private readonly Dictionary<string, XElem> assetClipsByRef = [];
    private readonly Dictionary<XElem, List<XElem>> markersByClip = [];
    private readonly Dictionary<XElem, (Dictionary<string, object?> Metadata, int Entries, long Chars)> metadataByAssetClip = [];
    private int objects;
    private long work;
    private long copied;

    internal FcpxReader(XElem root, FcpxReadOptions options)
    {
        this.root = root;
        this.options = options;
        if (root.Name != "fcpxml")
        {
            throw new FcpxParseException("not-fcpxml", $"The root element is '{Text.Truncate(root.Name)}', not 'fcpxml'.");
        }

        foreach (var resources in root.ChildrenNamed("resources"))
        {
            foreach (var child in resources.Children)
            {
                var id = child.Get("id");
                if (id is null)
                {
                    continue;
                }

                switch (child.Name)
                {
                    case "asset":
                        assets.TryAdd(id, child);
                        break;
                    case "format":
                        formats.TryAdd(id, child);
                        break;
                    case "media":
                        media.TryAdd(id, child);
                        break;
                }
            }
        }

        var scope = root.FindChild("event") ?? root;
        foreach (var assetClip in scope.ChildrenNamed("asset-clip"))
        {
            var reference = assetClip.Get("ref");
            if (reference is not null)
            {
                assetClipsByRef.TryAdd(reference, assetClip);
            }
        }
    }

    internal static List<FcpxDroppedElement> FindDropped(XElem root)
    {
        var order = new List<string>();
        var first = new Dictionary<string, XElem>();
        var counts = new Dictionary<string, int>();
        var overflow = 0;
        var pending = new Stack<XElem>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var element = pending.Pop();
            if (!KnownElements.Contains(element.Name))
            {
                if (counts.TryGetValue(element.Name, out var count))
                {
                    counts[element.Name] = count + 1;
                }
                else if (order.Count >= MaxDroppedNames)
                {
                    overflow++;
                }
                else
                {
                    counts[element.Name] = 1;
                    first[element.Name] = element;
                    order.Add(element.Name);
                }

                continue;
            }

            if (element.Name == "md")
            {
                continue;
            }

            for (var index = element.Children.Count - 1; index >= 0; index--)
            {
                pending.Push(element.Children[index]);
            }
        }

        var result = order.Select(name => new FcpxDroppedElement(name, first[name].PathFromRoot(), counts[name])).ToList();
        if (overflow > 0)
        {
            result.Add(new FcpxDroppedElement("(other names)", string.Empty, overflow));
        }

        return result;
    }

    internal OtioObject ToOtio()
    {
        if (FindPath("library") is not null)
        {
            return FromEvent(FindPath("library", "event") ?? throw Missing("The library has no event."));
        }

        if (root.FindChild("event") is { } eventElement)
        {
            return FromEvent(eventElement);
        }

        if (root.FindChild("project") is { } project)
        {
            return FromProject(project);
        }

        if (root.FindChild("asset-clip") is not null || root.FindChild("ref-clip") is not null)
        {
            return FromClips();
        }

        throw new FcpxParseException("no-timeline-content", "The document has no library, event, project or clip to read.");
    }

    private static FcpxParseException Missing(string message, string code = "missing-element") => new(code, message);

    private static string Required(XElem element, string name) =>
        element.Get(name) ?? throw Missing($"The '{element.Name}' element has no '{name}' attribute.", "missing-attribute");

    private XElem? FindPath(params string[] names)
    {
        IEnumerable<XElem> level = [root];
        foreach (var name in names)
        {
            level = level.SelectMany(element => element.ChildrenNamed(name)).ToList();
        }

        return level.FirstOrDefault();
    }

    private OtioObject FromEvent(XElem eventElement)
    {
        var container = new SerializableCollection { Name = Native(Required(eventElement, "name")) };
        Count();
        foreach (var project in eventElement.ChildrenNamed("project"))
        {
            container.Children.Add(FromProject(project));
        }

        return container;
    }

    private Timeline FromProject(XElem project)
    {
        Count();
        var timeline = new Timeline { Name = Native(project.Get("name") ?? string.Empty) };
        var sequence = project.FindChild("sequence") ?? throw Missing("A project has no sequence.");
        timeline.Tracks = SequenceToStack(sequence, string.Empty, null, 0);
        return timeline;
    }

    private SerializableCollection FromClips()
    {
        var container = new SerializableCollection();
        Count();
        foreach (var assetClip in root.ChildrenNamed("asset-clip"))
        {
            container.Children.Add(BuildComposable(assetClip, assetClip.Get("format"), 0));
        }

        foreach (var refClip in root.ChildrenNamed("ref-clip"))
        {
            container.Children.Add(BuildComposable(refClip, "r1", 0));
        }

        return container;
    }

    private void Charge(long amount = 1)
    {
        work += amount;
        if (work > options.MaxWork)
        {
            throw new FcpxLimitException("work-limit-exceeded", $"Reading the document needs more than {options.MaxWork} units of work; a resource is probably referenced too many times.");
        }
    }

    private void Copy(long characters)
    {
        copied += characters;
        if (copied > options.MaxCopiedChars)
        {
            throw new FcpxLimitException("copy-limit-exceeded", $"Reading the document copies more than {options.MaxCopiedChars} characters; a long value is probably referenced too many times.");
        }
    }

    private string Native(string value)
    {
        Copy(value.Length + 16);
        return value;
    }

    private void Count()
    {
        Charge();
        if (++objects > options.MaxObjects)
        {
            throw new FcpxLimitException("too-many-objects", $"The document builds more than {options.MaxObjects} objects.");
        }
    }

    private Stack SequenceToStack(XElem sequence, string name, TimeRange? sourceRange, int depth)
    {
        if (depth > options.MaxCompoundDepth)
        {
            throw new FcpxLimitException("compound-too-deep", $"Compound clips nest deeper than the limit of {options.MaxCompoundDepth}.");
        }

        Count();
        var sequenceFormat = sequence.Get("format");
        var laneOrder = new List<string>();
        var itemsByLane = new Dictionary<string, List<TimelineItem>>();
        foreach (var element in sequence.Iter())
        {
            Charge();
            if (!ComposableElements.Contains(element.Name))
            {
                continue;
            }

            var composable = BuildComposable(element, sequenceFormat, depth);
            var (offset, lane) = OffsetAndLane(element, sequenceFormat);
            if (!itemsByLane.TryGetValue(lane, out var items))
            {
                items = [];
                itemsByLane[lane] = items;
                laneOrder.Add(lane);
            }

            items.Add(new TimelineItem(offset, composable, AudioOnly(element)));
        }

        var stack = new Stack { Name = Native(name), SourceRange = sourceRange };
        laneOrder.Sort(StringComparer.Ordinal);
        foreach (var lane in laneOrder)
        {
            var sorted = itemsByLane[lane].OrderBy(item => item.Offset, Comparer<RationalTime>.Create((left, right) => left < right ? -1 : (left > right ? 1 : 0))).ToList();
            Count();
            var track = new Track { Name = Native(lane), Kind = sorted.All(item => item.AudioOnly) ? "Audio" : "Video" };
            var duration = new RationalTime(0, 1);
            foreach (var item in sorted)
            {
                var frameDiff = GapFrames(item.Offset, duration, sequenceFormat);
                if (frameDiff > 0)
                {
                    var gap = CreateGap(0, frameDiff, sequenceFormat);
                    track.Children.Add(gap);
                    duration += gap.SourceRange!.Value.Duration;
                }

                track.Children.Add(item.Composable);
                duration += ((Item)item.Composable).SourceRange!.Value.Duration;
            }

            stack.Children.Add(track);
        }

        return stack;
    }

    private Composable BuildComposable(XElem element, string? defaultFormat, int depth)
    {
        Count();
        var timingClip = TimingClip(element);
        var sourceRange = TimeRangeOf(timingClip, FormatIdForClip(element, defaultFormat));
        Item composable;
        if (element.Name != "ref-clip")
        {
            composable = new Clip
            {
                Name = Native(Required(timingClip, "name")),
                MediaReference = ReferenceFromId(element.Get("ref"), defaultFormat),
                SourceRange = sourceRange,
            };
        }
        else
        {
            var mediaElement = CompoundClipById(element.Get("ref"));
            var sequence = mediaElement.FindChild("sequence") ?? throw Missing("A compound clip has no sequence.");
            composable = SequenceToStack(sequence, Required(mediaElement, "name"), sourceRange, depth + 1);
        }

        if (!markersByClip.TryGetValue(timingClip, out var markers))
        {
            markers = [];
            foreach (var descendant in timingClip.Iter())
            {
                Charge();
                if (!ReferenceEquals(descendant, timingClip) && descendant.Name == "marker")
                {
                    markers.Add(descendant);
                }
            }
            markersByClip[timingClip] = markers;
        }

        foreach (var marker in markers)
        {
            Count();
            composable.Markers.Add(MarkerOf(marker, defaultFormat));
        }

        return composable;
    }

    private Marker MarkerOf(XElem element, string? defaultFormat)
    {
        var completed = element.Get("completed");
        string color;
        if (string.IsNullOrEmpty(completed))
        {
            color = "PURPLE";
        }
        else if (completed == "1")
        {
            color = "GREEN";
        }
        else if (completed == "0")
        {
            color = "RED";
        }
        else
        {
            throw new FcpxParseException("invalid-marker-completed", $"A marker has completed='{Text.Truncate(completed)}'; only 0 and 1 are defined.");
        }

        return new Marker { Name = Native(element.Get("value") ?? string.Empty), MarkedRange = TimeRangeOf(element, defaultFormat), Color = color };
    }

    private bool AudioOnly(XElem element)
    {
        if (element.Name == "audio")
        {
            return true;
        }

        if (element.Name == "asset-clip")
        {
            var asset = AssetById(element.Get("ref"));
            return asset is not null && asset.Children.Count > 0 && (asset.Get("hasVideo") ?? "0") == "0";
        }

        return element.Name == "ref-clip" && (element.Get("srcEnable") ?? "video") == "audio";
    }

    private Gap CreateGap(long startFrame, double frames, string? defaultFormat)
    {
        Count();
        var rate = FormatRate(defaultFormat);
        return new Gap { SourceRange = new TimeRange(new RationalTime(startFrame, rate), new RationalTime(frames, rate)) };
    }

    private double GapFrames(RationalTime offset, RationalTime filled, string? sequenceFormat)
    {
        if (!options.ExactRates)
        {
            return (long)offset.Value - filled.Value;
        }

        var rate = FormatRate(sequenceFormat);
        var difference = ExactTime.SnapToFrame(offset.ValueRescaledTo(rate) - filled.ValueRescaledTo(rate));
        if (Math.Abs(difference) > options.MaxFrames)
        {
            throw new FcpxLimitException("number-out-of-range", "A gap is longer than the limit of frames.");
        }

        return difference / rate > TimeRange.DefaultEpsilonSeconds ? difference : 0;
    }

    private XElem TimingClip(XElem element)
    {
        var current = element;
        while (current.Name is not ("clip" or "asset-clip" or "ref-clip"))
        {
            Charge();
            current = current.Parent ?? throw Missing($"A '{Text.Truncate(element.Name)}' element is not inside a clip.", "orphan-element");
        }

        return current;
    }

    private (RationalTime Offset, string Lane) OffsetAndLane(XElem element, string? defaultFormat)
    {
        var clipFormatId = FormatIdForClip(element, defaultFormat);
        var clip = TimingClip(element);
        var parent = clip.Parent ?? throw Missing("A clip has no parent.", "orphan-element");
        var parentFormatId = FormatIdForClip(parent, defaultFormat);
        string lane;
        bool spine;
        if (parent.Name == "spine" && !string.IsNullOrEmpty(parent.Get("lane")))
        {
            lane = parent.Get("lane")!;
            parent = parent.Parent ?? throw Missing("A spine has no parent.", "orphan-element");
            spine = true;
        }
        else
        {
            lane = clip.Get("lane") ?? "0";
            spine = false;
        }

        if (options.ExactRates)
        {
            return (ExactOffset(clip, parent, spine, clipFormatId), lane);
        }

        var clipOffsetFrames = NumberOfFrames(clip.Get("offset"), clipFormatId);
        var parentStartFrames = spine ? 0 : NumberOfFrames(parent.Get("start"), parentFormatId);
        var parentOffsetFrames = NumberOfFrames(parent.Get("offset"), parentFormatId);
        var frames = checked(clipOffsetFrames - parentStartFrames + parentOffsetFrames);
        return (new RationalTime(frames, FormatFrameRate(clipFormatId)), lane);
    }

    private RationalTime ExactOffset(XElem clip, XElem parent, bool spine, string? clipFormatId)
    {
        var frameDuration = ExactFrameDuration(clipFormatId);
        var (clipNumerator, clipDenominator) = ExactTime.Seconds(clip.Get("offset"));
        var (startNumerator, startDenominator) = spine ? (System.Numerics.BigInteger.Zero, System.Numerics.BigInteger.One) : ExactTime.Seconds(parent.Get("start"));
        var (offsetNumerator, offsetDenominator) = ExactTime.Seconds(parent.Get("offset"));
        var numerator = (clipNumerator * startDenominator * offsetDenominator) - (startNumerator * clipDenominator * offsetDenominator) + (offsetNumerator * clipDenominator * startDenominator);
        var denominator = clipDenominator * startDenominator * offsetDenominator;
        return ExactTime.FromSeconds(numerator, denominator, frameDuration, options.MaxFrames);
    }

    private string? FormatIdForClip(XElem clip, string? defaultFormat)
    {
        var reference = clip.Get("ref");
        if (string.IsNullOrEmpty(reference) || clip.Name == "gap")
        {
            return defaultFormat;
        }

        var resource = AssetById(reference);
        if (resource is null)
        {
            resource = CompoundClipById(reference).FindChild("sequence") ?? throw Missing("A compound clip has no sequence.");
        }

        return resource.Get("format") ?? defaultFormat;
    }

    private MediaReference ReferenceFromId(string? assetId, string? defaultFormat)
    {
        var asset = AssetById(assetId) ?? throw Missing($"The asset '{Text.Truncate(assetId)}' is not defined in the resources.", "missing-resource");
        if (string.IsNullOrEmpty(asset.Get("src")))
        {
            return new MissingReference();
        }

        var formatId = asset.Get("format") ?? defaultFormat;
        var availableRange = new TimeRange(TimeOf(asset.Get("start"), formatId), TimeOf(asset.Get("duration"), formatId));
        var metadata = new Dictionary<string, object?>();
        if (assetId is not null && assetClipsByRef.TryGetValue(assetId, out var assetClip))
        {
            if (!metadataByAssetClip.TryGetValue(assetClip, out var cached))
            {
                var built = CreateMetadata(assetClip);
                cached = (built, CountEntries(built), CharsOf(built));
                metadataByAssetClip[assetClip] = cached;
            }

            Charge(1 + cached.Entries);
            Copy(cached.Chars * 2);
            metadata = cached.Metadata;
        }

        var reference = new ExternalReference { TargetUrl = Native(asset.Get("src")!), AvailableRange = availableRange };
        reference.Metadata["fcpx"] = metadata;
        return reference;
    }

    private Dictionary<string, object?> CreateMetadata(XElem item)
    {
        var metadata = new Dictionary<string, object?>();
        foreach (var element in item.Iter())
        {
            Charge();
            switch (element.Name)
            {
                case "md":
                    if (!metadata.TryGetValue("metadata", out var entries))
                    {
                        entries = new List<object?>();
                        metadata["metadata"] = entries;
                    }

                    ((List<object?>)entries!).Add(new Dictionary<string, object?> { [Required(element, "key")] = element.Get("value") });
                    break;
                case "note":
                    metadata["note"] = element.Text;
                    break;
                case "keyword":
                    if (!metadata.TryGetValue("keywords", out var keywords))
                    {
                        keywords = new List<object?>();
                        metadata["keywords"] = keywords;
                    }

                    var attributes = new Dictionary<string, object?>();
                    foreach (var attribute in element.Attributes)
                    {
                        attributes[attribute.Key] = attribute.Value;
                    }

                    ((List<object?>)keywords!).Add(attributes);
                    break;
            }
        }

        return metadata;
    }

    private static long CharsOf(object? value) => value switch
    {
        string text => text.Length + 8,
        Dictionary<string, object?> dictionary => dictionary.Sum(pair => pair.Key.Length + 8 + CharsOf(pair.Value)),
        List<object?> list => list.Sum(CharsOf) + 8,
        _ => 8,
    };

    private static int CountEntries(Dictionary<string, object?> metadata) =>
        metadata.Values.Sum(value => value is List<object?> list ? list.Count : 1);

    private string FrameDurationOf(string? formatId)
    {
        var mediaFormat = FormatById(formatId);
        return mediaFormat.Get("frameDuration") ?? throw Missing($"The format '{Text.Truncate(formatId)}' has no frameDuration.", "missing-attribute");
    }

    private int FormatFrameRate(string? formatId) => FcpxTime.FrameRate(FrameDurationOf(formatId), options.MaxFrameRate);

    private FrameDuration ExactFrameDuration(string? formatId) => ExactTime.ParseFrameDuration(FrameDurationOf(formatId), options.MaxFrameRate);

    private double FormatRate(string? formatId) => options.ExactRates ? ExactFrameDuration(formatId).Rate : FormatFrameRate(formatId);

    private RationalTime TimeOf(string? text, string? formatId) =>
        options.ExactRates
            ? ExactTime.ToRationalTime(text, ExactFrameDuration(formatId), options.MaxFrames)
            : ToRationalTime(text, FormatFrameRate(formatId));

    private long NumberOfFrames(string? timeValue, string? formatId) =>
        timeValue is null or "0s" ? 0 : FcpxTime.NumberOfFrames(timeValue, FrameDurationOf(formatId), options.MaxFrames);

    private TimeRange TimeRangeOf(XElem element, string? formatId)
    {
        if (options.ExactRates)
        {
            var frameDuration = ExactFrameDuration(formatId);
            return new TimeRange(ExactTime.ToRationalTime(element.Get("start") ?? "0s", frameDuration, options.MaxFrames), ExactTime.ToRationalTime(element.Get("duration"), frameDuration, options.MaxFrames));
        }

        var rate = FormatFrameRate(formatId);
        return new TimeRange(ToRationalTime(element.Get("start") ?? "0s", rate), ToRationalTime(element.Get("duration"), rate));
    }

    private RationalTime ToRationalTime(string? rationalNumber, int fps) => FcpxTime.ToRationalTime(rationalNumber, fps, options.MaxFrames);

    private XElem? AssetById(string? id) => id is not null && assets.TryGetValue(id, out var asset) ? asset : null;

    private XElem FormatById(string? id) =>
        id is not null && formats.TryGetValue(id, out var format) ? format : throw Missing($"The format '{Text.Truncate(id)}' is not defined in the resources.", "missing-resource");

    private XElem CompoundClipById(string? id) =>
        id is not null && media.TryGetValue(id, out var element) ? element : throw Missing($"The compound clip '{Text.Truncate(id)}' is not defined in the resources.", "missing-resource");

    private sealed record TimelineItem(RationalTime Offset, Composable Composable, bool AudioOnly);
}

/// <summary>An element name the reader skipped because upstream does not read it, with the path of its first occurrence and how often it occurred.</summary>
public sealed record FcpxDroppedElement(string Name, string FirstPath, int Count);
