// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Globalization;
using System.Text;
using System.Xml;

namespace OtioSharp.Adapters.Fcpx;

internal sealed class FcpxWriter
{
    private static readonly (double Rate, string FrameDuration)[] FrameDurations =
    [
        (23.98, "1001/24000s"),
        (24, "25/600s"),
        (25, "1/25s"),
        (29.97, "1001/30000s"),
        (30, "100/3000s"),
        (50, "1/50s"),
        (59.94, "1001/60000s"),
        (60, "1/60s"),
    ];

    private readonly OtioObject input;
    private readonly FcpxWriteOptions options;
    private XElem fcpxml;
    private XElem resources;
    private XElem eventResource;
    private readonly List<Timeline> timelines;
    private readonly Dictionary<string, XElem> formatsByFrameDuration = [];
    private readonly Dictionary<string, XElem> formatsById = [];
    private readonly HashSet<XElem> exactFormats = [];
    private readonly Dictionary<string, XElem> assetsBySrc = [];
    private readonly Dictionary<string, XElem> assetsById = [];
    private readonly Dictionary<string, XElem> mediaByName = [];
    private readonly Dictionary<string, XElem> mediaById = [];
    private readonly Dictionary<string, XElem> assetClipsByName = [];
    private readonly Dictionary<XElem, SpineState> spines = [];
    private int resourceCount;
    private int itemCount;
    private long work;
    private int nativeLookups;
    private long outputChars;
    private long pendingChars;

    internal FcpxWriter(OtioObject input, FcpxWriteOptions options)
    {
        this.input = input;
        this.options = options;
        fcpxml = new XElem("fcpxml");
        fcpxml.Attributes.Add(new KeyValuePair<string, string>("version", "1.8"));
        resources = fcpxml.Add("resources");
        timelines = input switch
        {
            Timeline timeline => [timeline],
            SerializableCollection or Composition => Descendants(input).OfType<Timeline>().ToList(),
            _ => throw new FcpxUnsupportedException("unsupported-input", $"A {input.SchemaName} cannot be written; pass a Timeline, a SerializableCollection, a Stack or a Track."),
        };

        eventResource = timelines.Count > 1 ? fcpxml.Add("event", ("name", EventName())) : fcpxml;
    }

    internal long Work => work;

    internal int NativeLookups => nativeLookups;

    internal long OutputChars => outputChars;

    internal string ToXml()
    {
        using var text = new StringWriter();
        WriteTo(text);
        ReleaseTree();
        return text.ToString();
    }

    private void ReleaseTree()
    {
        fcpxml = null!;
        resources = null!;
        eventResource = null!;
        formatsByFrameDuration.Clear();
        formatsById.Clear();
        exactFormats.Clear();
        assetsBySrc.Clear();
        assetsById.Clear();
        mediaByName.Clear();
        mediaById.Clear();
        assetClipsByName.Clear();
        spines.Clear();
    }

    internal void WriteTo(TextWriter target)
    {
        XElem.Meter = AddOutput;
        try
        {
            BuildTree();
        }
        finally
        {
            XElem.Meter = null;
        }

        Serialize(target);
    }

    private void BuildTree()
    {
        foreach (var project in timelines)
        {
            var topSequence = StackToSequence(project.Tracks, false, 0);
            var projectElement = new XElem("project");
            projectElement.Attributes.Add(new KeyValuePair<string, string>("name", project.Name));
            projectElement.Attributes.Add(new KeyValuePair<string, string>("uid", UidOf(project.Metadata, string.Empty)));
            projectElement.Append(topSequence);
            eventResource.Append(projectElement);
        }

        if (timelines.Count == 0)
        {
            foreach (var clip in Descendants(input).OfType<Clip>())
            {
                if (clip.Parent is null)
                {
                    AddAsset(clip, false);
                }
            }

            foreach (var stack in Descendants(input).OfType<Stack>())
            {
                eventResource.Append(ElementForItem(stack, 0, true, true, 0)!);
            }
        }

        MoveMarkersToEnd(fcpxml);
    }

    internal static IEnumerable<OtioObject> Descendants(OtioObject root)
    {
        var pending = new Stack<OtioObject>();
        foreach (var child in ChildrenOf(root).Reverse())
        {
            pending.Push(child);
        }

        while (pending.Count > 0)
        {
            var next = pending.Pop();
            yield return next;
            foreach (var child in ChildrenOf(next).Reverse())
            {
                pending.Push(child);
            }
        }
    }

    private static IEnumerable<OtioObject> ChildrenOf(OtioObject item) => item switch
    {
        SerializableCollection collection => collection.Children.ToList(),
        Composition composition => composition.Children.Cast<OtioObject>().ToList(),
        Timeline timeline => timeline.Tracks.Children.Cast<OtioObject>().ToList(),
        _ => [],
    };

    private static FcpxUnsupportedException Unsupported(string code, string message) => new(code, message);

    private static void MoveMarkersToEnd(XElem root)
    {
        foreach (var element in root.Iter())
        {
            var firstMarker = element.Children.FindIndex(child => child.Name == "marker");
            if (firstMarker < 0)
            {
                continue;
            }

            var others = element.Children.Where(child => child.Name != "marker").ToList();
            var markers = element.Children.Where(child => child.Name == "marker").ToList();
            element.Children.Clear();
            element.Children.AddRange(others);
            element.Children.AddRange(markers);
        }
    }

    private (string FrameDuration, bool Exact)? FrameDurationFor(double framerate)
    {
        if (options.ExactRates && ExactTime.NtscNumeratorOf(framerate) is { } ntsc)
        {
            return ("1001/" + ntsc.ToString(CultureInfo.InvariantCulture) + "s", true);
        }

        var truncated = Math.Truncate(framerate);
        foreach (var (rate, frameDuration) in FrameDurations)
        {
            if (rate == truncated)
            {
                return (frameDuration, false);
            }
        }

        foreach (var (rate, frameDuration) in FrameDurations)
        {
            if (rate == framerate)
            {
                return (frameDuration, false);
            }
        }

        return null;
    }

    private static bool IsMissing(MediaReference? reference) => reference is null or MissingReference;

    private static IDictionary<string, object?>? AsDictionary(object? value) => value as IDictionary<string, object?>;

    private string EventName()
    {
        var name = (input as MetadataObject)?.Name;
        if (!string.IsNullOrEmpty(name))
        {
            return name;
        }

        if (options.DefaultEventName is not null)
        {
            return options.DefaultEventName;
        }

        var today = DateTime.Today;
        return string.Create(CultureInfo.InvariantCulture, $"{today.Month:00}-{today.Day,2}-{today.Year % 100:00}");
    }

    private string UidOf(IDictionary<string, object?> metadata, string fallback)
    {
        if (!metadata.TryGetValue("fcpx", out var fcpx))
        {
            return fallback;
        }

        var dictionary = AsDictionary(fcpx) ?? throw Unsupported("invalid-metadata", "The 'fcpx' metadata must be a dictionary.");
        if (!dictionary.TryGetValue("uid", out var uid) || uid is null or false or "")
        {
            return fallback;
        }

        return uid as string ?? throw Unsupported("invalid-metadata", "The 'fcpx' uid must be a string.");
    }

    private string NextResourceId() => "r" + (++resourceCount).ToString(CultureInfo.InvariantCulture);

    private void AddOutput(long chars)
    {
        outputChars += chars;
        if (outputChars > options.MaxOutputChars)
        {
            throw new FcpxLimitException("output-limit-exceeded", $"The output is longer than the limit of {options.MaxOutputChars} characters.");
        }

        pendingChars += chars;
        Charge(pendingChars >> 6);
        pendingChars &= 63;
    }

    private RationalTime DurationOf(Item item)
    {
        if (item is Stack { SourceRange: null } stack)
        {
            var pending = new Stack<OtioObject>();
            pending.Push(stack);
            while (pending.Count > 0)
            {
                Charge(1);
                foreach (var child in ChildrenOf(pending.Pop()))
                {
                    pending.Push(child);
                }
            }
        }

        return item.Duration;
    }

    private void Charge(long units)
    {
        work += units;
        if (work > options.MaxWork)
        {
            throw new FcpxLimitException("work-limit-exceeded", $"Writing needs more than the limit of {options.MaxWork} work units.");
        }
    }

    private void CountItem()
    {
        Charge(1);
        if (++itemCount > options.MaxItems)
        {
            throw new FcpxLimitException("too-many-items", $"The timeline has more than {options.MaxItems} items.");
        }
    }

    private string Rational(RationalTime time) => FcpxTime.CalculateRationalNumber(time.Value, time.Rate, options.MaxFrames, options.ExactRates);

    private string FromRational(RationalTime time) => FcpxTime.FromRationalTime(time, options.MaxFrames, options.ExactRates);

    private XElem StackToSequence(Stack stack, bool compoundClip, int depth)
    {
        if (depth > options.MaxNesting)
        {
            throw new FcpxLimitException("nesting-too-deep", $"Stacks nest deeper than the limit of {options.MaxNesting}.");
        }

        RejectUnsupported(stack);
        var formatElement = FindOrCreateFormatFrom(DurationOf(stack));
        var sequence = new XElem("sequence");
        sequence.Attributes.Add(new KeyValuePair<string, string>("duration", Rational(DurationOf(stack))));
        sequence.Attributes.Add(new KeyValuePair<string, string>("format", formatElement.Get("id")!));
        var spine = sequence.Add("spine");
        var videoTracks = new List<Track>();
        var audioTracks = new List<Track>();
        foreach (var child in stack.Children)
        {
            if (child is not Track track)
            {
                throw Unsupported("unsupported-nesting", $"A stack holds a {child.SchemaName} where a Track is expected.");
            }

            RejectUnsupported(track);
            switch (track.Kind)
            {
                case "Video":
                    videoTracks.Add(track);
                    break;
                case "Audio":
                    audioTracks.Add(track);
                    break;
                default:
                    throw Unsupported("unsupported-track-kind", $"A track has the kind '{Text.Truncate(track.Kind)}'; only Video and Audio tracks can be written.");
            }
        }

        for (var index = 0; index < videoTracks.Count; index++)
        {
            TrackForSpine(videoTracks[index], index, spine, compoundClip, depth);
        }

        for (var index = 0; index < audioTracks.Count; index++)
        {
            TrackForSpine(audioTracks[index], -(index + 1), spine, compoundClip, depth);
        }

        return sequence;
    }

    private void RejectUnsupported(Item item)
    {
        if (!item.Enabled)
        {
            throw Unsupported("unsupported-disabled", $"'{Text.Truncate((item as MetadataObject)?.Name)}' is disabled; FCPXML written by this adapter would enable it.");
        }

        if (item.Effects.Count > 0)
        {
            throw Unsupported("unsupported-effect", $"'{Text.Truncate(item.Name)}' has effects (retimes, filters); they cannot be written and are not dropped silently.");
        }
    }

    private void TrackForSpine(Track track, int laneId, XElem spine, bool compound, int depth)
    {
        var lanable = new List<(Composable Item, RationalTime? Start)>();
        foreach (var (descendant, start) in DescendantsWithStarts(track))
        {
            Charge(1);
            switch (descendant)
            {
                case Transition:
                    throw Unsupported("unsupported-transition", "A track contains a transition; transitions cannot be written and are not dropped silently.");
                case Track nested when nested.Parent is Track:
                    throw Unsupported("unsupported-nesting", "A track is nested inside another track.");
                case Clip or Gap or Stack:
                    lanable.Add(((Composable)descendant, start));
                    break;
            }
        }

        string? connectedFormatId = null;
        foreach (var (child, knownStart) in lanable)
        {
            if (ItemInCompoundClip(child) && !compound)
            {
                continue;
            }

            var childElement = ElementForItem((Item)child, laneId, false, compound, depth, knownStart)!;
            if (laneId == 0)
            {
                spine.Append(childElement);
                SpineOf(spine).AddPrimary(this, childElement);
                continue;
            }

            if (child is Gap)
            {
                continue;
            }

            if (child.Parent is null || !child.Parent.IsSameObject(track))
            {
                throw Unsupported("unsupported-nesting", "A connected clip inside a compound clip is nested more than one level below its track.");
            }

            var start = CanonicalTime(knownStart ?? NativeStart((Item)child, "An item has no range in its parent."));
            var formatId = connectedFormatId ??= TrackFormatId(track);
            Charge(2);
            var parentElement = SpineOf(spine).Find(this, start, formatId)
                ?? throw Unsupported("connected-clip-without-parent", "A clip on an upper track starts where the first video track has no clip; FCPXML needs a clip to connect it to.");
            var offset = OffsetBasedOnParent(childElement, parentElement, formatId);
            childElement.Set("offset", FromRational(offset));
            parentElement.Append(childElement);
        }
    }

    private RationalTime CanonicalTime(RationalTime time) =>
        options.ExactRates && ExactTime.NtscNumeratorOf(time.Rate) is { } ntsc
            ? new RationalTime(ExactTime.SnapToFrame(time.Value), ExactTime.CanonicalNtscRate(ntsc))
            : time;

    private string TrackFormatId(Track track)
    {
        Charge(track.Children.Count + 1);
        return FindOrCreateFormatFrom(track.Duration).Get("id")!;
    }

    private RationalTime NativeStart(Item item, string message)
    {
        nativeLookups++;
        Charge(item.Parent is Composition composition ? composition.Children.Count / 100 + 1 : 1);
        return (item.TrimmedRangeInParent ?? throw Unsupported("unsupported-nesting", message)).StartTime;
    }

    private IEnumerable<(OtioObject Item, RationalTime? Start)> DescendantsWithStarts(OtioObject root)
    {
        var pending = new Stack<(OtioObject Item, RationalTime? Start)>();
        foreach (var entry in ChildrenWithStarts(root).AsEnumerable().Reverse())
        {
            pending.Push(entry);
        }

        while (pending.Count > 0)
        {
            var next = pending.Pop();
            yield return next;
            foreach (var entry in ChildrenWithStarts(next.Item).AsEnumerable().Reverse())
            {
                pending.Push(entry);
            }
        }
    }

    internal List<(OtioObject Item, RationalTime? Start)> ChildrenWithStarts(OtioObject parent)
    {
        var children = ChildrenOf(parent).ToList();
        var result = new List<(OtioObject Item, RationalTime? Start)>(children.Count);
        if (parent is not Track track)
        {
            foreach (var child in children)
            {
                result.Add((child, null));
            }

            return result;
        }

        var durations = new List<RationalTime?>(children.Count);
        var accumulators = new Dictionary<double, RationalTime>();
        var computable = true;
        foreach (var child in children)
        {
            Charge(1);
            if (child is Item item)
            {
                var duration = DurationOf(item);
                durations.Add(duration);
                if (!accumulators.ContainsKey(duration.Rate))
                {
                    accumulators[duration.Rate] = new RationalTime(0, duration.Rate);
                    computable &= accumulators.Count <= MaxFoldedRates;
                }
            }
            else
            {
                durations.Add(null);
                computable &= child is Transition;
            }
        }

        var trim = track.SourceRange;
        var rates = computable ? accumulators.Keys.ToArray() : [];
        for (var index = 0; index < children.Count; index++)
        {
            RationalTime? start = null;
            if (computable && durations[index] is { } own)
            {
                start = TrimmedStart(trim, accumulators[own.Rate], own);
                foreach (var rate in rates)
                {
                    accumulators[rate] += own;
                }

                Charge(rates.Length - 1);
            }

            result.Add((children[index], start));
        }

        return result;
    }

    private const int MaxFoldedRates = 16;

    private static RationalTime? TrimmedStart(TimeRange? trim, RationalTime start, RationalTime duration)
    {
        if (trim is not { } limit)
        {
            return start;
        }

        var range = new TimeRange(start, duration);
        if (Near(limit.StartTime, range.EndTimeExclusive) || Near(limit.EndTimeExclusive, range.StartTime))
        {
            return null;
        }

        if (limit.StartTime >= range.EndTimeExclusive || limit.EndTimeExclusive <= range.StartTime)
        {
            return null;
        }

        if (Near(range.StartTime, limit.StartTime))
        {
            return null;
        }

        if (range.StartTime < limit.StartTime)
        {
            range = new TimeRange(limit.StartTime, RationalTime.DurationFromStartEndTime(limit.StartTime, range.EndTimeExclusive));
        }

        if (Near(range.EndTimeExclusive, limit.EndTimeExclusive))
        {
            return null;
        }

        if (range.EndTimeExclusive > limit.EndTimeExclusive)
        {
            range = new TimeRange(range.StartTime, RationalTime.DurationFromStartEndTime(range.StartTime, limit.EndTimeExclusive));
        }

        if (Near(limit.StartTime, range.StartTime) || Near(limit.EndTimeExclusive, range.EndTimeExclusive))
        {
            return null;
        }

        var newStart = limit.StartTime < range.StartTime ? range.StartTime : limit.StartTime;
        if (Near(newStart, range.EndTimeExclusive) || newStart > range.EndTimeExclusive)
        {
            return null;
        }

        var end = limit.EndTimeExclusive < range.EndTimeExclusive ? limit.EndTimeExclusive : range.EndTimeExclusive;
        var remaining = (end - newStart).Value;
        return remaining < 0 || (remaining != 0 && Math.Abs(remaining) <= 1e-9 * (1 + Math.Abs(end.Value) + Math.Abs(newStart.Value))) ? null : newStart;
    }

    private static bool Near(RationalTime left, RationalTime right)
    {
        var a = left.Value / left.Rate;
        var b = right.Value / right.Rate;
        return a != b && Math.Abs(a - b) <= 1e-9 * (1 + Math.Max(Math.Abs(a), Math.Abs(b)));
    }

    private bool ItemInCompoundClip(Composable item)
    {
        var stackCount = 0;
        var parent = item.Parent;
        while (parent is not null)
        {
            Charge(1);
            if (parent is Stack)
            {
                stackCount++;
            }

            parent = parent.Parent;
        }

        return stackCount > 1;
    }

    private XElem? ElementForItem(Item item, int lane, bool refOnly, bool compound, int depth, RationalTime? knownStart = null)
    {
        CountItem();
        RejectUnsupported(item);
        var duration = Rational(DurationOf(item));
        XElem element;
        switch (item)
        {
            case Clip clip:
                var assetId = AddAsset(clip, compound);
                element = ElementForClip(clip, assetId, duration, lane, knownStart);
                break;
            case Gap gap:
                element = ElementForGap(gap, duration, knownStart);
                break;
            case Stack stack:
                element = ElementForStack(stack, duration, refOnly, depth, knownStart);
                break;
            default:
                return null;
        }

        if (lane != 0)
        {
            element.Set("lane", lane.ToString(CultureInfo.InvariantCulture));
        }

        foreach (var marker in item.Markers)
        {
            CountItem();
            var markerElement = new XElem("marker");
            markerElement.Attributes.Add(new KeyValuePair<string, string>("start", FromRational(marker.MarkedRange.StartTime)));
            markerElement.Attributes.Add(new KeyValuePair<string, string>("duration", FromRational(marker.MarkedRange.Duration)));
            markerElement.Attributes.Add(new KeyValuePair<string, string>("value", marker.Name));
            if (marker.Color == "RED")
            {
                markerElement.Set("completed", "0");
            }

            if (marker.Color == "GREEN")
            {
                markerElement.Set("completed", "1");
            }

            element.Append(markerElement);
        }

        return element;
    }

    private XElem ElementForClip(Clip item, string assetId, string duration, int lane, RationalTime? knownStart)
    {
        var rangeStart = knownStart ?? NativeStart(item, $"The clip '{Text.Truncate(item.Name)}' has no range in a parent.");
        var element = new XElem("clip");
        element.Attributes.Add(new KeyValuePair<string, string>("name", item.Name));
        element.Attributes.Add(new KeyValuePair<string, string>("offset", FromRational(rangeStart)));
        element.Attributes.Add(new KeyValuePair<string, string>("duration", duration));
        var source = item.SourceRange ?? throw Unsupported("missing-source-range", $"The clip '{Text.Truncate(item.Name)}' has no source range.");
        var start = FromRational(source.StartTime);
        if (start != "0s")
        {
            element.Set("start", start);
        }

        var track = item.Parent as Track ?? throw Unsupported("unsupported-nesting", $"The clip '{Text.Truncate(item.Name)}' is not directly inside a track.");
        if (track.Kind == "Video")
        {
            element.Add("video", ("offset", "0s"), ("ref", assetId), ("duration", FindAssetDuration(item)));
        }
        else
        {
            var gap = element.Add("gap", ("name", "Gap"), ("offset", "0s"), ("duration", FindAssetDuration(item)));
            var audio = gap.Add("audio", ("offset", "0s"), ("ref", assetId), ("duration", FindAssetDuration(item)));
            if (lane != 0)
            {
                audio.Set("lane", lane.ToString(CultureInfo.InvariantCulture));
            }
        }

        return element;
    }

    private XElem ElementForGap(Gap item, string duration, RationalTime? knownStart)
    {
        var rangeStart = knownStart ?? NativeStart(item, "A gap has no range in a parent.");
        var element = new XElem("gap");
        element.Attributes.Add(new KeyValuePair<string, string>("name", "Gap"));
        element.Attributes.Add(new KeyValuePair<string, string>("duration", duration));
        element.Attributes.Add(new KeyValuePair<string, string>("offset", FromRational(rangeStart)));
        element.Attributes.Add(new KeyValuePair<string, string>("start", "3600s"));
        return element;
    }

    private XElem ElementForStack(Stack item, string duration, bool refOnly, int depth, RationalTime? knownStart)
    {
        var mediaElement = AddCompoundClip(item, depth);
        var element = new XElem("ref-clip");
        element.Attributes.Add(new KeyValuePair<string, string>("name", item.Name));
        element.Attributes.Add(new KeyValuePair<string, string>("duration", duration));
        element.Attributes.Add(new KeyValuePair<string, string>("ref", mediaElement.Get("id")!));
        if (!refOnly)
        {
            var rangeStart = knownStart ?? NativeStart(item, "A stack has no range in a parent.");
            element.Set("offset", FromRational(rangeStart));
            var source = item.SourceRange ?? throw Unsupported("missing-source-range", $"The stack '{Text.Truncate(item.Name)}' has no source range.");
            element.Set("start", FromRational(source.StartTime));
        }

        if (item.Parent is Track { Kind: "Audio" })
        {
            element.Set("srcEnable", "audio");
        }

        return element;
    }

    private string FindAssetDuration(Clip item)
    {
        if (!IsMissing(item.MediaReference))
        {
            return Rational(AvailableRangeOf(item).Duration);
        }

        return Rational(item.Duration);
    }

    private string FindAssetStart(Clip item)
    {
        if (!IsMissing(item.MediaReference))
        {
            return Rational(AvailableRangeOf(item).StartTime);
        }

        var source = item.SourceRange ?? throw Unsupported("missing-source-range", $"The clip '{Text.Truncate(item.Name)}' has no source range.");
        return Rational(source.StartTime);
    }

    private static TimeRange AvailableRangeOf(Clip item)
    {
        if (item.MediaReference is not ExternalReference reference)
        {
            throw Unsupported("unsupported-media-reference", $"The clip '{Text.Truncate(item.Name)}' uses a {item.MediaReference?.SchemaName} media reference; only ExternalReference and MissingReference can be written.");
        }

        return reference.AvailableRange ?? throw Unsupported("missing-available-range", $"The external reference of '{Text.Truncate(item.Name)}' has no available range.");
    }

    private XElem FindOrCreateFormatFrom(RationalTime duration)
    {
        var (frameDuration, exact) = FrameDurationFor(duration.Rate)
            ?? throw Unsupported("unsupported-frame-rate", $"The frame rate {duration.Rate.ToString(CultureInfo.InvariantCulture)} has no FCPXML frame duration; supported rates are 23.98, 24, 25, 29.97, 30, 50, 59.94 and 60; with ExactRates set on the write options the exact rates 24000/1001, 30000/1001, 60000/1001 and 120000/1001 are also supported.");
        var key = exact ? "exact:" + frameDuration : frameDuration;
        if (formatsByFrameDuration.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var format = resources.Add("format", ("id", NextResourceId()), ("frameDuration", frameDuration), ("name", string.Empty));
        formatsByFrameDuration[key] = format;
        formatsById[format.Get("id")!] = format;
        if (exact)
        {
            exactFormats.Add(format);
        }

        return format;
    }

    private string AddAsset(Clip clip, bool compoundOnly)
    {
        var formatElement = FindOrCreateFormatFrom(clip.Duration);
        var asset = CreateAssetElement(clip, formatElement);
        if (!compoundOnly && !(assetClipsByName.TryGetValue(clip.Name, out var existing) && existing.Children.Count > 0))
        {
            CreateAssetClipElement(clip, formatElement, asset.Get("id")!);
        }

        if (clip.Parent is null)
        {
            asset.Set("hasAudio", "1");
            asset.Set("hasVideo", "1");
            return asset.Get("id")!;
        }

        if (clip.Parent is Track { Kind: "Audio" })
        {
            asset.Set("hasAudio", "1");
        }

        if (clip.Parent is Track { Kind: "Video" })
        {
            asset.Set("hasVideo", "1");
        }

        return asset.Get("id")!;
    }

    private void CreateAssetClipElement(Clip clip, XElem formatElement, string resourceId)
    {
        var duration = FindAssetDuration(clip);
        var assetClip = eventResource.Add("asset-clip", ("name", clip.Name), ("format", formatElement.Get("id")!), ("ref", resourceId), ("duration", duration));
        assetClipsByName.TryAdd(clip.Name, assetClip);
        if (IsMissing(clip.MediaReference))
        {
            return;
        }

        IDictionary<string, object?> fcpxMetadata = new Dictionary<string, object?>();
        if (clip.MediaReference!.Metadata.TryGetValue("fcpx", out var fcpx))
        {
            fcpxMetadata = AsDictionary(fcpx) ?? throw Unsupported("invalid-metadata", "The 'fcpx' metadata of a media reference must be a dictionary.");
        }

        fcpxMetadata.TryGetValue("note", out var note);
        if (note is not null and not "" && note is not false)
        {
            var noteElement = assetClip.Add("note");
            noteElement.Text = note as string ?? throw Unsupported("invalid-metadata", "A note must be a string.");
        }

        if (fcpxMetadata.TryGetValue("keywords", out var keywords) && keywords is not null)
        {
            foreach (var keyword in (keywords as System.Collections.IEnumerable) ?? throw Unsupported("invalid-metadata", "The keywords must be a list."))
            {
                var attributes = AsDictionary(keyword) ?? throw Unsupported("invalid-metadata", "A keyword must be a dictionary of attributes.");
                var keywordElement = assetClip.Add("keyword");
                foreach (var attribute in attributes)
                {
                    VerifyAttributeName(attribute.Key);
                    keywordElement.Attributes.Add(new KeyValuePair<string, string>(attribute.Key, attribute.Value as string ?? throw Unsupported("invalid-metadata", "A keyword attribute must be a string.")));
                }
            }
        }

        if (fcpxMetadata.TryGetValue("metadata", out var entries) && entries is not null)
        {
            var metadataElement = assetClip.Add("metadata");
            foreach (var entry in (entries as System.Collections.IEnumerable) ?? throw Unsupported("invalid-metadata", "The metadata must be a list."))
            {
                var pair = AsDictionary(entry);
                if (pair is null || pair.Count != 1)
                {
                    throw Unsupported("invalid-metadata", "Each metadata entry must be a dictionary with exactly one key and value.");
                }

                var (key, value) = pair.First();
                metadataElement.Add("md", ("key", key), ("value", value as string ?? throw Unsupported("invalid-metadata", "A metadata value must be a string.")));
            }
        }
    }

    private static void VerifyAttributeName(string name)
    {
        try
        {
            XmlConvert.VerifyNCName(name);
        }
        catch (Exception error) when (error is XmlException or ArgumentException)
        {
            throw Unsupported("invalid-xml-name", $"'{Text.Truncate(name)}' cannot be an XML attribute name: " + Text.Truncate(error.Message));
        }

        if (name.StartsWith("xmlns", StringComparison.Ordinal))
        {
            throw Unsupported("invalid-xml-name", "Attribute names starting with 'xmlns' are refused.");
        }
    }

    private XElem CreateAssetElement(Clip clip, XElem formatElement)
    {
        var targetUrl = TargetUrlFromClip(clip);
        if (assetsBySrc.TryGetValue(targetUrl, out var existing))
        {
            return existing;
        }

        var formatId = formatElement.Get("id")!;
        var id = NextResourceId();
        var asset = resources.Add("asset", ("name", clip.Name), ("src", targetUrl), ("format", formatId), ("id", id), ("duration", FindAssetDuration(clip)), ("start", FindAssetStart(clip)), ("hasAudio", "0"), ("hasVideo", "0"));
        assetsBySrc[targetUrl] = asset;
        assetsById[id] = asset;
        return asset;
    }

    private static string TargetUrlFromClip(Clip clip)
    {
        if (!IsMissing(clip.MediaReference))
        {
            return (clip.MediaReference as ExternalReference ?? throw Unsupported("unsupported-media-reference", $"The clip '{Text.Truncate(clip.Name)}' uses a {clip.MediaReference!.SchemaName} media reference; only ExternalReference and MissingReference can be written.")).TargetUrl;
        }

        return "file:///tmp/" + clip.Name;
    }

    private XElem AddCompoundClip(Stack item, int depth)
    {
        if (mediaByName.TryGetValue(item.Name, out var existing))
        {
            return existing;
        }

        var resourceId = NextResourceId();
        var name = item.Name.Length > 0 ? item.Name : "compound_clip_" + resourceId;
        var mediaElement = resources.Add("media", ("name", name), ("id", resourceId));
        mediaByName.TryAdd(name, mediaElement);
        mediaById[resourceId] = mediaElement;
        var uid = UidOf(item.Metadata, string.Empty);
        if (uid.Length > 0)
        {
            mediaElement.Set("uid", uid);
        }

        mediaElement.Append(StackToSequence(item, true, depth + 1));
        return mediaElement;
    }

    private SpineState SpineOf(XElem spine)
    {
        if (!spines.TryGetValue(spine, out var state))
        {
            state = new SpineState();
            spines[spine] = state;
        }

        return state;
    }

    private RationalTime OffsetBasedOnParent(XElem child, XElem parent, string defaultFormatId)
    {
        var parentClock = ClockOfElement(parent, defaultFormatId);
        var parentOffset = parentClock.Parse(parent.Get("offset"), options.MaxFrames);
        var childOffset = ClockOfElement(child, defaultFormatId).Parse(child.Get("offset"), options.MaxFrames);
        var parentStart = parentClock.Parse(parent.Get("start"), options.MaxFrames);
        return childOffset - parentOffset + parentStart;
    }

    private FormatClock ClockOfElement(XElem element, string defaultFormatId)
    {
        string? formatId = null;
        switch (element.Name)
        {
            case "gap":
                formatId = defaultFormatId;
                break;
            case "ref-clip":
                formatId = element.Get("ref") is { } mediaId && mediaById.TryGetValue(mediaId, out var mediaElement)
                    ? mediaElement.FindChild("sequence")?.Get("format")
                    : null;
                break;
            case "clip":
                var gap = element.FindChild("gap");
                var assetRef = gap is not null ? gap.FindChild("audio")?.Get("ref") : element.FindChild("video")?.Get("ref");
                formatId = assetRef is not null && assetsById.TryGetValue(assetRef, out var assetElement) ? assetElement.Get("format") : null;
                break;
            case "asset-clip":
                formatId = element.Get("ref") is { } ref2 && assetsById.TryGetValue(ref2, out var asset) ? asset.Get("format") : null;
                break;
        }

        if (formatId is null || !formatsById.TryGetValue(formatId, out var format))
        {
            throw Unsupported("internal-structure", "A written element refers to a format that was not written.");
        }

        return exactFormats.Contains(format)
            ? new FormatClock(0, ExactTime.ParseFrameDuration(format.Get("frameDuration")!, int.MaxValue - 1))
            : new FormatClock(FcpxTime.FrameRate(format.Get("frameDuration")!, int.MaxValue - 1), null);
    }

    private void Serialize(TextWriter target)
    {
        Validate(fcpxml);
        var output = new CountingWriter(target, options.MaxOutputChars);
        output.Write("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE fcpxml>\n");
        var settings = new XmlWriterSettings
        {
            Indent = true,
            IndentChars = "    ",
            NewLineChars = "\n",
            NewLineHandling = NewLineHandling.Entitize,
            OmitXmlDeclaration = true,
            ConformanceLevel = ConformanceLevel.Fragment,
            CheckCharacters = true,
            CloseOutput = false,
        };

        using (var writer = XmlWriter.Create(output, settings))
        {
            WriteElement(writer, fcpxml);
        }

        output.Write('\n');
        output.Flush();
    }

    private void Validate(XElem root)
    {
        foreach (var element in root.Iter())
        {
            foreach (var attribute in element.Attributes)
            {
                VerifyAttributeName(attribute.Key);
                VerifyText(attribute.Value, $"the '{attribute.Key}' attribute of '{element.Name}'");
            }

            if (element.Text is not null)
            {
                VerifyText(element.Text, $"the text of '{element.Name}'");
            }
        }
    }

    private void VerifyText(string value, string where)
    {
        if (value.Length > options.MaxStringLength)
        {
            throw new FcpxLimitException("value-too-long", $"A value is longer than the limit of {options.MaxStringLength} characters.");
        }

        try
        {
            XmlConvert.VerifyXmlChars(value);
        }
        catch (XmlException)
        {
            throw Unsupported("invalid-xml-character", $"{where} contains a character that XML cannot hold (a control character or an unpaired surrogate).");
        }
    }

    private static void WriteElement(XmlWriter writer, XElem element)
    {
        writer.WriteStartElement(element.Name);
        foreach (var attribute in element.Attributes)
        {
            writer.WriteAttributeString(attribute.Key, attribute.Value);
        }

        if (element.Text is not null)
        {
            writer.WriteString(element.Text);
        }

        foreach (var child in element.Children)
        {
            WriteElement(writer, child);
        }

        writer.WriteEndElement();
    }

    private sealed class SpineState
    {
        private readonly List<XElem> primaryItems = [];
        private readonly Dictionary<string, ParentIndex> indexes = [];

        internal void AddPrimary(FcpxWriter owner, XElem element)
        {
            primaryItems.Add(element);
            foreach (var index in indexes.Values)
            {
                index.Add(owner, element);
            }
        }

        internal XElem? Find(FcpxWriter owner, RationalTime time, string formatId)
        {
            if (!indexes.TryGetValue(formatId, out var index))
            {
                index = new ParentIndex(formatId);
                indexes[formatId] = index;
                foreach (var element in primaryItems)
                {
                    index.Add(owner, element);
                }
            }

            return index.Find(time);
        }
    }

    private sealed class ParentIndex(string formatId)
    {
        private readonly List<(XElem Element, RationalTime Offset, RationalTime Total)> candidates = [];
        private bool sorted = true;
        private FirstCover? firstCover;

        internal void Add(FcpxWriter owner, XElem element)
        {
            if (element.Name is not ("clip" or "asset-clip" or "gap" or "ref-clip") ||
                element.Get("lane") is not null ||
                (element.Name == "gap" && element.FindChild("audio") is not null))
            {
                return;
            }

            var clock = owner.ClockOfElement(element, formatId);
            var offset = clock.Parse(element.Get("offset"), owner.options.MaxFrames);
            var duration = clock.Parse(element.Get("duration"), owner.options.MaxFrames);
            var total = offset + duration;
            if (candidates.Count > 0)
            {
                var last = candidates[^1];
                sorted &= offset >= last.Offset && total >= last.Total;
            }

            firstCover = null;
            candidates.Add((element, offset, total));
        }

        internal XElem? Find(RationalTime time)
        {
            if (!sorted)
            {
                return (firstCover ??= FirstCover.Build([.. candidates.Select(candidate => (candidate.Offset, candidate.Total))])).Find(time) is int found ? candidates[found].Element : null;
            }

            int low = 0, high = candidates.Count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (candidates[middle].Total > time)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return low < candidates.Count && !(candidates[low].Offset > time) ? candidates[low].Element : null;
        }
    }

    private sealed class CountingWriter(TextWriter target, long limit) : TextWriter
    {
        private long written;

        public override System.Text.Encoding Encoding => target.Encoding;

        public override void Write(char value)
        {
            Count(1);
            target.Write(value);
        }

        public override void Write(char[] buffer, int index, int count)
        {
            Count(count);
            target.Write(buffer, index, count);
        }

        public override void Write(string? value)
        {
            Count(value?.Length ?? 0);
            target.Write(value);
        }

        public override void Write(ReadOnlySpan<char> buffer)
        {
            Count(buffer.Length);
            target.Write(buffer);
        }

        public override void Flush() => target.Flush();

        private void Count(int chars)
        {
            written += chars;
            if (written > limit)
            {
                throw new FcpxLimitException("output-limit-exceeded", $"The output is longer than the limit of {limit} characters.");
            }
        }
    }

    internal sealed class FirstCover
    {
        private readonly RationalTime[] points;
        private readonly int[] best;
        private readonly int size;

        private FirstCover(RationalTime[] points)
        {
            this.points = points;
            size = 1;
            while (size < Math.Max(1, points.Length - 1))
            {
                size <<= 1;
            }

            best = new int[2 * size];
            Array.Fill(best, int.MaxValue);
        }

        internal static FirstCover Build(IReadOnlyList<(RationalTime Offset, RationalTime Total)> candidates)
        {
            var all = new List<RationalTime>(candidates.Count * 2);
            foreach (var (offset, total) in candidates)
            {
                if (total > offset)
                {
                    all.Add(offset);
                    all.Add(total);
                }
            }

            all.Sort(Compare);
            var distinct = new List<RationalTime>(all.Count);
            foreach (var point in all)
            {
                if (distinct.Count == 0 || Compare(distinct[^1], point) != 0)
                {
                    distinct.Add(point);
                }
            }

            var cover = new FirstCover([.. distinct]);
            for (var index = 0; index < candidates.Count; index++)
            {
                var (offset, total) = candidates[index];
                if (total > offset)
                {
                    cover.Paint(cover.SlotOf(offset), cover.SlotOf(total) - 1, index);
                }
            }

            return cover;
        }

        internal int? Find(RationalTime time)
        {
            var slot = LastAtMost(time);
            if (slot < 0 || slot >= points.Length - 1)
            {
                return null;
            }

            var result = int.MaxValue;
            for (var node = slot + size; node >= 1; node >>= 1)
            {
                result = Math.Min(result, best[node]);
            }

            return result == int.MaxValue ? null : result;
        }

        private static int Compare(RationalTime left, RationalTime right) => left > right ? 1 : right > left ? -1 : 0;

        private int SlotOf(RationalTime point)
        {
            var low = 0;
            var high = points.Length - 1;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (Compare(points[middle], point) < 0)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low;
        }

        private int LastAtMost(RationalTime time)
        {
            var low = 0;
            var high = points.Length;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (Compare(points[middle], time) <= 0)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low - 1;
        }

        private void Paint(int from, int to, int index)
        {
            for (int left = from + size, right = to + size + 1; left < right; left >>= 1, right >>= 1)
            {
                if ((left & 1) == 1)
                {
                    best[left] = Math.Min(best[left], index);
                    left++;
                }

                if ((right & 1) == 1)
                {
                    right--;
                    best[right] = Math.Min(best[right], index);
                }
            }
        }
    }
}
