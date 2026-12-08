// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Globalization;

namespace OtioSharp.Adapters.Cmx3600;

internal interface IEdlEvent
{
    Item Clip { get; }

    string Reel { get; }

    RationalTime SourceOut { get; }

    RationalTime RecordOut { get; }

    int EditNumber { set; }

    string ToEdlFormat();
}

internal sealed class EventLine
{
    private readonly string kind;
    private readonly double rate;

    internal EventLine(bool video, double rate, string reel = "AX")
    {
        Reel = reel;
        kind = video ? "V" : "A";
        this.rate = rate;
        SourceIn = new RationalTime(0, rate);
        SourceOut = new RationalTime(0, rate);
        RecordIn = new RationalTime(0, rate);
        RecordOut = new RationalTime(0, rate);
        DissolveLength = new RationalTime(0, rate);
    }

    internal string Reel { get; set; }

    internal RationalTime SourceIn { get; set; }

    internal RationalTime SourceOut { get; set; }

    internal RationalTime RecordIn { get; set; }

    internal RationalTime RecordOut { get; set; }

    internal RationalTime DissolveLength { get; set; }

    internal string ToEdlFormat(int editNumber)
    {
        var edit = PyCompat.ZeroPad(editNumber, 3);
        var head = $"{edit}  {Reel.PadRight(8)} {kind.PadRight(5)} ";
        var times = $"{Timecodes.ToTimecode(SourceIn, rate)} {Timecodes.ToTimecode(SourceOut, rate)} {Timecodes.ToTimecode(RecordIn, rate)} {Timecodes.ToTimecode(RecordOut, rate)}";
        if (DissolveLength.Value > 0)
        {
            return head + "D " + PyCompat.ZeroPad(Timecodes.ToFrames(DissolveLength, rate), 3) + "    " + times;
        }

        return head + "C        " + times;
    }
}

internal sealed class CutEvent : IEdlEvent
{
    private readonly EventLine line;
    private readonly List<string> comments;

    internal CutEvent(Clip clip, Func<Item, TimeRange> recordRange, bool video, double rate, Cmx3600Style style, int? reelNameLength)
    {
        var reel = style == Cmx3600Style.Premiere ? "AX" : EdlComments.ReelFromClip(clip, reelNameLength);
        line = new EventLine(video, rate, reel);
        var sourceRange = Items.SourceRangeOf(clip);
        line.SourceIn = sourceRange.StartTime;
        line.SourceOut = sourceRange.EndTimeExclusive;

        var timingEffect = EdlComments.RelevantTimingEffect(clip);
        if (timingEffect is not null)
        {
            if (timingEffect.EffectName == "FreezeFrame")
            {
                line.SourceOut = line.SourceIn + new RationalTime(1, line.SourceIn.Rate);
            }
            else if (timingEffect.EffectName == "LinearTimeWarp")
            {
                if (timingEffect.TimeScalar == 0)
                {
                    throw new EdlNotSupportedException($"The LinearTimeWarp of clip '{clip.Name}' has a time scalar of zero.");
                }

                var value = Items.TrimmedRange(clip).Duration.Value / timingEffect.TimeScalar;
                line.SourceOut = line.SourceIn + new RationalTime(value, rate);
            }
        }

        var rangeInTimeline = recordRange(clip);
        line.RecordIn = rangeInTimeline.StartTime;
        line.RecordOut = rangeInTimeline.EndTimeExclusive;

        comments = EdlComments.Generate(clip, style, rate, reelNameLength, "FROM");
        Clip = clip;
    }

    public Item Clip { get; }

    public string Reel => line.Reel;

    public RationalTime SourceOut => line.SourceOut;

    public RationalTime RecordOut => line.RecordOut;

    public int EditNumber { private get; set; }

    public string ToEdlFormat() =>
        EdlLines.Join(line.ToEdlFormat(EditNumber), comments);
}

internal sealed class DissolveEvent : IEdlEvent
{
    private readonly EventLine cutLine;
    private readonly EventLine dissolveLine;
    private readonly List<string> fromComments = [];
    private readonly List<string> toComments;

    internal DissolveEvent(
        IEdlEvent? aSideEvent,
        Transition transition,
        Item bSideClip,
        Func<Item, TimeRange> recordRange,
        bool video,
        double rate,
        Cmx3600Style style,
        int? reelNameLength)
    {
        cutLine = new EventLine(video, rate);
        if (aSideEvent is not null)
        {
            cutLine.Reel = aSideEvent.Reel;
            cutLine.SourceIn = aSideEvent.SourceOut;
            cutLine.SourceOut = aSideEvent.SourceOut;
            cutLine.RecordIn = aSideEvent.RecordOut;
            cutLine.RecordOut = aSideEvent.RecordOut;
            fromComments = EdlComments.Generate(aSideEvent.Clip, style, rate, reelNameLength, "FROM");
        }
        else
        {
            cutLine.Reel = "BL";
        }

        dissolveLine = new EventLine(video, rate, EdlComments.ReelFromClip(bSideClip, reelNameLength));
        var sourceRange = Items.SourceRangeOf(bSideClip);
        dissolveLine.SourceIn = sourceRange.StartTime;
        dissolveLine.SourceOut = sourceRange.EndTimeExclusive;
        var rangeInTimeline = recordRange(bSideClip);
        dissolveLine.RecordIn = rangeInTimeline.StartTime;
        dissolveLine.RecordOut = rangeInTimeline.EndTimeExclusive;
        dissolveLine.DissolveLength = transition.OutOffset;

        toComments = EdlComments.Generate(bSideClip, style, rate, reelNameLength, "TO");
        Clip = bSideClip;
    }

    public Item Clip { get; }

    public string Reel => dissolveLine.Reel;

    public RationalTime SourceOut => dissolveLine.SourceOut;

    public RationalTime RecordOut => dissolveLine.RecordOut;

    public int EditNumber { private get; set; }

    public string ToEdlFormat() =>
        EdlLines.Join(cutLine.ToEdlFormat(EditNumber) + "\n" + dissolveLine.ToEdlFormat(EditNumber), fromComments, toComments);
}

internal static class EdlLines
{
    internal static string Join(string head, params List<string>[] tails)
    {
        var length = head.Length;
        var count = 0;
        foreach (var tail in tails)
        {
            count += tail.Count;
        }

        if (count == 0)
        {
            return head;
        }

        var builder = new System.Text.StringBuilder(head, length + (count * 48));
        foreach (var tail in tails)
        {
            foreach (var line in tail)
            {
                builder.Append('\n').Append(line);
            }
        }

        return builder.ToString();
    }
}

internal sealed class PreparedEdl
{
    private readonly string title;
    private readonly bool enabled;
    private readonly List<IEdlEvent> events;

    internal PreparedEdl(string title, bool enabled, List<IEdlEvent> events)
    {
        this.title = title;
        this.enabled = enabled;
        this.events = events;
    }

    internal void WriteTo(TextWriter output)
    {
        if (title.Length > 0)
        {
            output.Write("TITLE: ");
            output.Write(title);
            output.Write("\n\n");
        }

        if (!enabled)
        {
            return;
        }

        for (var index = 0; index < events.Count; index++)
        {
            events[index].EditNumber = index + 1;
            output.Write(events[index].ToEdlFormat());
            output.Write('\n');
        }
    }
}

internal static class EdlWriter
{
    internal static string Write(Timeline input, Cmx3600WriteOptions options)
    {
        var prepared = Prepare(input, options);
        using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        prepared.WriteTo(output);
        return output.ToString();
    }

    private static void RefuseOversizedTree(Timeline input)
    {
        var beyondAnyClip = new TimeRange(new RationalTime(1e15, 1), new RationalTime(0, 1));
        try
        {
            input.FindClips(beyondAnyClip, true);
        }
        catch (OtioException error) when (error.Code is not (OtioReadOptions.NestingTooDeepCode or OtioReadOptions.TooManyObjectsCode))
        {
        }
    }

    internal static bool NeedsPrivateCopy(Timeline input, Cmx3600Style style)
    {
        if (style == Cmx3600Style.Premiere)
        {
            return true;
        }

        RefuseOversizedTree(input);

        using var tracks = input.Tracks;
        var trackList = tracks.Children;
        if (trackList.Count == 0)
        {
            return true;
        }

        using var first = trackList[0];
        if (first is not Track track)
        {
            return true;
        }

        var children = track.Children;
        var count = children.Count;
        for (var index = 0; index < count; index++)
        {
            using var child = children[index];
            if (child is Transition)
            {
                return true;
            }
        }

        return false;
    }

    internal static PreparedEdl Prepare(Timeline input, Cmx3600WriteOptions options)
    {
        var tracks = input.Tracks.Children.Select(child => child as Track
            ?? throw new EdlNotSupportedException($"The timeline contains a {child.SchemaName}; only tracks are supported.")).ToList();
        var videoTracks = tracks.Where(track => track.Kind == "Video" && track.Enabled).ToList();
        var audioTracks = tracks.Where(track => track.Kind == "Audio" && track.Enabled).ToList();

        if (videoTracks.Count != 1)
        {
            throw new EdlNotSupportedException($"Only a single video track is supported, got: {videoTracks.Count}");
        }

        if (audioTracks.Count > 2)
        {
            throw new EdlNotSupportedException("No more than 2 audio tracks are supported.");
        }

        _ = Cmx3600Styles.Name(options.Style);
        var rate = options.Rate is > 0 ? options.Rate.Value : tracks[0].Duration.Rate;

        return ContentForTrack(input.Tracks, tracks[0], input.Name, rate, options);
    }

    private static PreparedEdl ContentForTrack(Stack stack, Track track, string title, double rate, Cmx3600WriteOptions options)
    {
        var style = options.Style;
        var reelNameLength = options.ReelNameLength;
        var children = track.Children;
        if (children.Count == 0)
        {
            throw new EdlNotSupportedException("The track to write has no children.");
        }

        if (children.Count > options.MaxEvents)
        {
            throw new EdlNotSupportedException($"The track has more than {options.MaxEvents} children (MaxEvents).");
        }

        if (children[children.Count - 1] is Transition lastTransition)
        {
            children.Add(new Gap
            {
                SourceRange = new TimeRange(lastTransition.Duration, new RationalTime(0.0, rate)),
            });
        }

        AdjustCutPoints(children, rate);

        var fastRanges = RecordRanges.TryCreate(stack, track);
        if (fastRanges is null && children.Count > options.MaxFallbackChildren)
        {
            throw new EdlNotSupportedException(
                $"A track with more than {options.MaxFallbackChildren} children must hold only clips, gaps and transitions that share one rate (MaxFallbackChildren).");
        }

        Func<Item, int, TimeRange> rangeOf = fastRanges is null
            ? (item, _) => Items.RangeInStack(item, stack)
            : fastRanges.Of;

        var events = new List<IEdlEvent>();
        var video = track.Kind == "Video";
        for (var index = 0; index < children.Count; index++)
        {
            var child = children[index];
            if (child is Transition)
            {
                continue;
            }

            var previous = index > 0 ? children[index - 1] : null;
            if (previous is Transition transition)
            {
                if (child is not (Clip or Gap))
                {
                    throw new EdlNotSupportedException($"A transition must be followed by a clip or gap; found a {child.SchemaName}.");
                }

                events.Add(new DissolveEvent(events.Count > 0 ? events[^1] : null, transition, (Item)child, item => rangeOf(item, index), video, rate, style, reelNameLength));
            }
            else if (child is Clip clip && clip.Enabled)
            {
                events.Add(new CutEvent(clip, item => rangeOf(item, index), video, rate, style, reelNameLength));
            }
            else if (child is not (Clip or Gap))
            {
                throw new EdlNotSupportedException($"The track contains a {child.SchemaName}; only clips, gaps and transitions are supported.");
            }
        }

        PyCompat.RejectLineBreaks(title, "timeline name");
        return new PreparedEdl(title, track.Enabled, events);
    }

    private static void AdjustCutPoints(OtioList<Composable> children, double rate)
    {
        for (var index = 0; index < children.Count; index++)
        {
            if (children[index] is not Transition transition)
            {
                continue;
            }

            if (index != 0)
            {
                Timecodes.ExtendSourceRangeDuration(NeighbourItem(children, index - 1, "before"), Timecodes.Negate(transition.InOffset));
            }

            var bSide = NeighbourItem(children, index + 1, "after");
            var sourceRange = Items.SourceRangeOf(bSide);
            bSide.SourceRange = new TimeRange(sourceRange.StartTime - transition.InOffset, sourceRange.Duration + transition.InOffset);

            var inOffset = transition.InOffset;
            transition.InOffset = new RationalTime(0.0, rate);
            transition.OutOffset += inOffset;
        }
    }

    private static Item NeighbourItem(OtioList<Composable> children, int index, string position) =>
        (children[index] is Clip or Gap ? (Item)children[index] : (Item?)null)
        ?? throw new EdlNotSupportedException($"A transition must have a clip or gap {position} it; found a {children[index].SchemaName}.");
}
