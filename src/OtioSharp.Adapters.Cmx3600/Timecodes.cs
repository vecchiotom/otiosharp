// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
namespace OtioSharp.Adapters.Cmx3600;

internal static class Timecodes
{
    internal static RationalTime FromTimecode(string timecode, double rate)
    {
        try
        {
            return RationalTime.FromTimecode(timecode, rate);
        }
        catch (OtioException error)
        {
            throw new EdlTimecodeException($"Invalid timecode '{timecode}' for rate {PyCompat.FloatRepr(rate)}: {error.Message}", error);
        }
    }

    internal static string ToTimecode(RationalTime time, double rate)
    {
        try
        {
            return time.ToTimecode(rate);
        }
        catch (OtioException error)
        {
            throw new EdlTimecodeException($"Cannot express {PyCompat.FloatRepr(time.Value)}/{PyCompat.FloatRepr(time.Rate)} as timecode at rate {PyCompat.FloatRepr(rate)}: {error.Message}", error);
        }
    }

    internal static int ToFrames(RationalTime time, double rate) => (int)time.ValueRescaledTo(rate);

    internal static RationalTime Negate(RationalTime time) => new(-time.Value, time.Rate);

    internal static TimeRange DurationExtendedBy(TimeRange range, RationalTime duration) =>
        new(range.StartTime, range.Duration + duration);

    internal static void ExtendSourceRangeDuration(Item item, RationalTime duration)
    {
        var range = item.SourceRange
            ?? throw new EdlNotSupportedException($"The {item.SchemaName} '{item.Name}' has no source range to extend.");
        item.SourceRange = DurationExtendedBy(range, duration);
    }
}
