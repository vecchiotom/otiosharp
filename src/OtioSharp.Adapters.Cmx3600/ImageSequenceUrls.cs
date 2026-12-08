// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Adapters.Cmx3600;

internal static class ImageSequenceUrls
{
    internal static string ForClip(Clip clip) => ForClip(clip, (ImageSequenceReference)clip.MediaReference!);

    internal static string ForClip(Clip clip, ImageSequenceReference reference)
    {
        var range = Items.TrimmedRange(clip);
        var start = FrameForTime(reference, range.StartTime);
        var end = FrameForTime(reference, range.EndTimeInclusive);
        return AbstractTargetUrl(reference, $"[{start}-{end}]");
    }

    internal static string AbstractTargetUrl(ImageSequenceReference reference, string symbol)
    {
        var baseUrl = reference.TargetUrlBase;
        if (!baseUrl.EndsWith('/'))
        {
            baseUrl += "/";
        }

        return baseUrl + reference.NamePrefix + symbol + reference.NameSuffix;
    }

    private static int FrameForTime(ImageSequenceReference reference, RationalTime time)
    {
        var available = reference.AvailableRange;
        if (available is null || !available.Value.Contains(time))
        {
            throw new EdlNotSupportedException("The clip range is outside the available range of its image sequence.");
        }

        return reference.StartFrame + Timecodes.ToFrames(time - available.Value.StartTime, reference.Rate);
    }
}

internal static class Items
{
    internal static TimeRange TrimmedRange(Item item)
    {
        if (item.SourceRange is { } sourceRange)
        {
            return sourceRange;
        }

        try
        {
            return item.TrimmedRange;
        }
        catch (Exception error) when (error is OtioException or InvalidOperationException)
        {
            throw new EdlNotSupportedException($"The {item.SchemaName} '{item.Name}' has neither a source range nor an available range.", error);
        }
    }

    internal static TimeRange SourceRangeOf(Item item) =>
        item.SourceRange
        ?? throw new EdlNotSupportedException($"The {item.SchemaName} '{item.Name}' has no source range.");

    internal static TimeRange RangeInStack(Item item, Stack stack)
    {
        var range = TrimmedRange(item);
        var start = range.StartTime;
        Item current = item;
        while (current.Parent is { } parent && !current.IsSameObject(stack))
        {
            start = start - TrimmedRange(current).StartTime + current.RangeInParent.StartTime;
            current = parent;
        }

        return new TimeRange(start, range.Duration);
    }
}

internal sealed class RecordRanges
{
    private const int MaxDistinctRates = 16;

    private readonly RationalTime[] offsets;
    private readonly Track track;
    private (RationalTime TrimmedStart, RationalTime StartInParent)? trackStart;

    private RecordRanges(RationalTime[] offsets, Track track)
    {
        this.offsets = offsets;
        this.track = track;
    }

    internal static RecordRanges? TryCreate(Stack stack, Track track)
    {
        if (track.Parent?.IsSameObject(stack) != true)
        {
            return null;
        }

        var children = track.Children;
        var durations = new RationalTime?[children.Count];
        var running = new Dictionary<double, RationalTime>();
        for (var index = 0; index < children.Count; index++)
        {
            using var child = children[index];
            if (child is Transition)
            {
                continue;
            }

            if (child is not Item item)
            {
                return null;
            }

            var duration = item.Duration;
            durations[index] = duration;
            if (!running.ContainsKey(duration.Rate))
            {
                if (running.Count >= MaxDistinctRates)
                {
                    return null;
                }

                running[duration.Rate] = new RationalTime(0, duration.Rate);
            }
        }

        var rates = running.Keys.ToArray();
        var offsets = new RationalTime[children.Count];
        for (var index = 0; index < children.Count; index++)
        {
            if (durations[index] is not { } duration)
            {
                offsets[index] = RationalTime.Zero;
                continue;
            }

            offsets[index] = running[duration.Rate];
            foreach (var rate in rates)
            {
                running[rate] = running[rate] + duration;
            }
        }

        return new RecordRanges(offsets, track);
    }

    internal TimeRange Of(Item item, int index)
    {
        var range = Items.TrimmedRange(item);
        var start = range.StartTime;
        start = start - range.StartTime + offsets[index];
        trackStart ??= (Items.TrimmedRange(track).StartTime, track.RangeInParent.StartTime);
        start = start - trackStart.Value.TrimmedStart + trackStart.Value.StartInParent;
        return new TimeRange(start, range.Duration);
    }
}
