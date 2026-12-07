// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Adapters.Cmx3600;

internal static class ImageSequenceUrls
{
    internal static string ForClip(Clip clip)
    {
        var reference = (ImageSequenceReference)clip.MediaReference!;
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
