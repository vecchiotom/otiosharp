using Xunit;

namespace OtioSharp.Tests;

public class TimeTests
{
    private static unsafe RationalTime NativeAdd(RationalTime left, RationalTime right)
    {
        RationalTime result;
        NativeMethods.RtAdd(left, right, &result);
        return result;
    }

    private static unsafe RationalTime NativeSubtract(RationalTime left, RationalTime right)
    {
        RationalTime result;
        NativeMethods.RtSubtract(left, right, &result);
        return result;
    }

    private static unsafe RationalTime NativeRescale(RationalTime time, double rate)
    {
        RationalTime result;
        NativeMethods.RtRescaledTo(time, rate, &result);
        return result;
    }

    public static IEnumerable<object[]> Pairs()
    {
        var times = new[]
        {
            new RationalTime(10, 24), new RationalTime(48, 24), new RationalTime(5, 30),
            new RationalTime(1001, 30000), new RationalTime(0, 25), new RationalTime(-7, 48),
        };
        foreach (var left in times)
        {
            foreach (var right in times)
            {
                yield return new object[] { left, right };
            }
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Arithmetic_matches_opentime(RationalTime left, RationalTime right)
    {
        Assert.Equal(NativeAdd(left, right), left + right);
        Assert.Equal(NativeSubtract(left, right), left - right);
        Assert.Equal(NativeRescale(left, right.Rate), left.RescaledTo(right.Rate));
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public unsafe void Range_operations_match_opentime(RationalTime left, RationalTime right)
    {
        var first = new TimeRange(left, new RationalTime(12, left.Rate));
        var second = new TimeRange(right, new RationalTime(30, right.Rate));

        TimeRange extended;
        NativeMethods.TrExtendedBy(first, second, &extended);

        Assert.Equal(extended, first.ExtendedBy(second));
        Assert.Equal(NativeMethods.TrIntersects(first, second) != 0, first.Intersects(second));
        Assert.Equal(NativeMethods.TrContainsTime(first, right) != 0, first.Contains(right));
    }

    [Fact]
    public unsafe void Touching_ranges_do_not_intersect_like_opentime()
    {
        var first = new TimeRange(new RationalTime(0, 24), new RationalTime(24, 24));
        var second = new TimeRange(new RationalTime(24, 24), new RationalTime(24, 24));

        Assert.Equal(NativeMethods.TrIntersects(first, second) != 0, first.Intersects(second));
        Assert.False(first.Intersects(second));
    }

    [Fact]
    public unsafe void Transform_matches_opentime()
    {
        var transform = new TimeTransform(new RationalTime(10, 24), 2, 48);
        var time = new RationalTime(5, 24);

        RationalTime native;
        NativeMethods.TtAppliedToTime(transform.Offset, transform.Scale, transform.Rate, time, &native);

        Assert.Equal(native, transform.AppliedTo(time));
    }

    [Fact]
    public void Timecode_round_trips_through_opentime()
    {
        var time = new RationalTime(86400 + 25, 24);

        var timecode = time.ToTimecode(24);
        var parsed = RationalTime.FromTimecode(timecode, 24);

        Assert.Equal("01:00:01:01", timecode);
        Assert.Equal(time, parsed);
    }

    [Fact]
    public void Drop_frame_timecode_is_formatted()
    {
        var timecode = new RationalTime(1800, 29.97).ToTimecode(29.97, DropFrameMode.ForceYes);

        Assert.Contains(';', timecode);
    }
}
