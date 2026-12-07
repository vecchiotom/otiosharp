using System.Runtime.InteropServices;

namespace OtioSharp;

/// <summary>Controls drop-frame handling when formatting timecode.</summary>
public enum DropFrameMode
{
    /// <summary>Use drop-frame for 29.97 and 59.94 rates, non-drop otherwise.</summary>
    InferFromRate = -1,
    /// <summary>Never use drop-frame.</summary>
    ForceNo = 0,
    /// <summary>Always use drop-frame.</summary>
    ForceYes = 1,
}

/// <summary>A point in time as a value counted at a rate, matching opentime's RationalTime.</summary>
/// <remarks>
/// Equality follows opentime and ignores the representation: <c>new RationalTime(1, 24)</c> equals <c>new RationalTime(2, 48)</c>, because one time rescaled to the other's rate has the same value. The comparison is exact on doubles, so times computed by different routes can differ in the last bit; use <see cref="AlmostEqual(RationalTime, double)"/> for those, remembering that its delta is in units of the other time's rate. The hash code is computed from the time in seconds rounded to microseconds.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct RationalTime(double Value, double Rate) : IComparable<RationalTime>
{
    /// <summary>Equality as in opentime: this time rescaled to the other's rate has the other's value, so 1/24 equals 2/48.</summary>
    public bool Equals(RationalTime other) => ValueRescaledTo(other.Rate) == other.Value;

    /// <summary>Hash of the time in seconds rounded to microseconds; values that compare equal hash alike except at rounding boundaries.</summary>
    public override int GetHashCode() => Math.Round(Value / Rate, 6).GetHashCode();

    /// <summary>The time 0 at a rate of 1.</summary>
    public static RationalTime Zero => new(0, 1);

    /// <summary>The time in seconds.</summary>
    public double ToSeconds() => ValueRescaledTo(1);

    /// <summary>The value expressed at <paramref name="newRate"/>.</summary>
    public double ValueRescaledTo(double newRate) => newRate == Rate ? Value : Value * newRate / Rate;

    /// <summary>This time expressed at another rate.</summary>
    public RationalTime RescaledTo(double newRate) => new(ValueRescaledTo(newRate), newRate);

    /// <summary>This time expressed at another rate.</summary>
    public RationalTime RescaledTo(RationalTime other) => RescaledTo(other.Rate);

    /// <summary>Creates a time from seconds.</summary>
    public static RationalTime FromSeconds(double seconds) => new(seconds, 1);

    /// <summary>Creates a time from a frame number at a rate.</summary>
    public static RationalTime FromFrames(double frame, double rate) => new(frame, rate);

    /// <summary>The value truncated to a whole frame number.</summary>
    public int ToFrames() => (int)Value;

    /// <summary>Whether this time, rescaled to the rate of <paramref name="other"/>, differs from <paramref name="other"/>'s value by no more than <paramref name="delta"/>. The delta is in units of the other time's rate (frames at 24 means 1/24 s), not in seconds, as in opentime.</summary>
    public bool AlmostEqual(RationalTime other, double delta = 0) =>
        Math.Abs(ValueRescaledTo(other.Rate) - other.Value) <= delta;

    /// <summary>The sum of two times, expressed at the higher of the two rates.</summary>
    public static RationalTime operator +(RationalTime left, RationalTime right) =>
        left.Rate < right.Rate
            ? new RationalTime(left.ValueRescaledTo(right.Rate) + right.Value, right.Rate)
            : new RationalTime(right.ValueRescaledTo(left.Rate) + left.Value, left.Rate);

    /// <summary>The difference of two times, expressed at the higher of the two rates.</summary>
    public static RationalTime operator -(RationalTime left, RationalTime right) =>
        left.Rate < right.Rate
            ? new RationalTime(left.ValueRescaledTo(right.Rate) - right.Value, right.Rate)
            : new RationalTime(left.Value - right.ValueRescaledTo(left.Rate), left.Rate);

    /// <summary>Whether <paramref name="left"/> is later than <paramref name="right"/>, compared in seconds regardless of rate.</summary>
    public static bool operator >(RationalTime left, RationalTime right) => left.Value / left.Rate > right.Value / right.Rate;

    /// <summary>Whether <paramref name="left"/> is later than or the same as <paramref name="right"/>, compared in seconds regardless of rate.</summary>
    public static bool operator >=(RationalTime left, RationalTime right) => left.Value / left.Rate >= right.Value / right.Rate;

    /// <summary>Whether <paramref name="left"/> is earlier than <paramref name="right"/>, compared in seconds regardless of rate.</summary>
    public static bool operator <(RationalTime left, RationalTime right) => !(left >= right);

    /// <summary>Whether <paramref name="left"/> is earlier than or the same as <paramref name="right"/>, compared in seconds regardless of rate.</summary>
    public static bool operator <=(RationalTime left, RationalTime right) => !(left > right);

    /// <summary>Orders two times by their value in seconds, regardless of rate; consistent with the comparison operators, not with <see cref="Equals(RationalTime)"/>, which also compares exact rescaled values.</summary>
    public int CompareTo(RationalTime other) => (Value / Rate).CompareTo(other.Value / other.Rate);

    /// <summary>The duration between a start and an exclusive end time.</summary>
    public static RationalTime DurationFromStartEndTime(RationalTime start, RationalTime endExclusive) =>
        endExclusive.Rate == start.Rate
            ? new RationalTime(endExclusive.Value - start.Value, start.Rate)
            : new RationalTime(endExclusive.ValueRescaledTo(start.Rate) - start.Value, start.Rate);

    /// <summary>Formats the time as a SMPTE timecode string at <paramref name="rate"/>.</summary>
    public unsafe string ToTimecode(double rate, DropFrameMode dropFrame = DropFrameMode.InferFromRate)
    {
        NativeError error = default;
        var text = NativeMethods.RtToTimecode(this, rate, (int)dropFrame, &error);
        if (text == IntPtr.Zero)
        {
            throw new OtioException(error.Code, error.GetMessage());
        }

        try
        {
            return Marshal.PtrToStringUTF8(text) ?? string.Empty;
        }
        finally
        {
            NativeMethods.StringFree(text);
        }
    }

    /// <summary>Parses a SMPTE timecode string at <paramref name="rate"/>.</summary>
    public static unsafe RationalTime FromTimecode(string timecode, double rate)
    {
        ArgumentNullException.ThrowIfNull(timecode);
        NativeError error = default;
        RationalTime result;
        error.ThrowIfFailed(NativeMethods.RtFromTimecode(timecode, rate, &result, &error));
        return result;
    }
}

/// <summary>A span of time: a start and a duration, matching opentime's TimeRange.</summary>
/// <remarks>
/// Equality is tolerant, as in opentime: two ranges are equal when their starts and their durations each differ by less than <see cref="DefaultEpsilonSeconds"/>. A tolerant equality cannot have a matching hash, so <see cref="GetHashCode"/> is constant and a <see cref="TimeRange"/> is a poor dictionary key or set member.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct TimeRange(RationalTime StartTime, RationalTime Duration)
{
    /// <summary>The tolerance opentime uses when comparing ranges, in seconds.</summary>
    public const double DefaultEpsilonSeconds = 1.0 / (2 * 192000.0);

    /// <summary>Equality as in opentime: start and duration each differ by less than <see cref="DefaultEpsilonSeconds"/>.</summary>
    public bool Equals(TimeRange other) =>
        Math.Abs((StartTime - other.StartTime).ToSeconds()) < DefaultEpsilonSeconds
        && Math.Abs((Duration - other.Duration).ToSeconds()) < DefaultEpsilonSeconds;

    /// <summary>A constant: the tolerant equality cannot be paired with a finer hash.</summary>
    public override int GetHashCode() => 0;

    /// <summary>The first time after the range.</summary>
    public RationalTime EndTimeExclusive => Duration + StartTime.RescaledTo(Duration);

    /// <summary>The last time inside the range.</summary>
    public RationalTime EndTimeInclusive
    {
        get
        {
            var end = EndTimeExclusive;
            if ((end - StartTime.RescaledTo(Duration)).Value > 1)
            {
                return Duration.Value != Math.Floor(Duration.Value)
                    ? new RationalTime(Math.Floor(end.Value), end.Rate)
                    : end - new RationalTime(1, Duration.Rate);
            }

            return StartTime;
        }
    }

    /// <summary>Creates a range from a start and an exclusive end time.</summary>
    public static TimeRange FromStartEndTime(RationalTime start, RationalTime endExclusive) =>
        new(start, RationalTime.DurationFromStartEndTime(start, endExclusive));

    /// <summary>The smallest range that contains this range and <paramref name="other"/>.</summary>
    public TimeRange ExtendedBy(TimeRange other)
    {
        var start = StartTime < other.StartTime ? StartTime : other.StartTime;
        var end = EndTimeExclusive > other.EndTimeExclusive ? EndTimeExclusive : other.EndTimeExclusive;
        return FromStartEndTime(start, end);
    }

    /// <summary>Whether the time or range lies inside this range.</summary>
    public bool Contains(RationalTime time) => StartTime <= time && time < EndTimeExclusive;

    /// <summary>Whether <paramref name="other"/> lies strictly inside this range: it must start at least <paramref name="epsilonSeconds"/> after this range starts and end at least that much before this range ends, so with the default epsilon a range does not contain itself or a range that shares an edge with it. With an epsilon of 0 a range contains itself.</summary>
    public bool Contains(TimeRange other, double epsilonSeconds = DefaultEpsilonSeconds)
    {
        var (thisStart, thisEnd, otherStart, otherEnd) = Seconds(other);
        return otherStart - thisStart >= epsilonSeconds && thisEnd - otherEnd >= epsilonSeconds;
    }

    /// <summary>Whether <paramref name="other"/> starts inside this range and ends after it ends, each by at least <paramref name="epsilonSeconds"/>. It is one-sided: it is false when <paramref name="other"/> ends before or at this range's end, so use <see cref="Intersects(TimeRange, double)"/> for a symmetric test.</summary>
    public bool Overlaps(TimeRange other, double epsilonSeconds = DefaultEpsilonSeconds)
    {
        var (thisStart, thisEnd, otherStart, otherEnd) = Seconds(other);
        return otherStart - thisStart >= epsilonSeconds && thisEnd - otherStart >= epsilonSeconds && otherEnd - thisEnd >= epsilonSeconds;
    }

    /// <summary>Whether the range intersects <paramref name="other"/>.</summary>
    public bool Intersects(TimeRange other, double epsilonSeconds = DefaultEpsilonSeconds)
    {
        var (thisStart, thisEnd, otherStart, otherEnd) = Seconds(other);
        return otherEnd - thisStart >= epsilonSeconds && thisEnd - otherStart >= epsilonSeconds;
    }

    private (double ThisStart, double ThisEnd, double OtherStart, double OtherEnd) Seconds(TimeRange other) =>
        (StartTime.ToSeconds(), EndTimeExclusive.ToSeconds(), other.StartTime.ToSeconds(), other.EndTimeExclusive.ToSeconds());
}

/// <summary>An offset and scale applied to times, matching opentime's TimeTransform.</summary>
public readonly record struct TimeTransform(RationalTime Offset, double Scale = 1, double Rate = -1)
{
    /// <summary>Applies the offset and scale to a time.</summary>
    public RationalTime AppliedTo(RationalTime time)
    {
        var result = new RationalTime(time.Value * Scale, time.Rate) + Offset;
        var targetRate = Rate > 0 ? Rate : time.Rate;
        return targetRate > 0 ? result.RescaledTo(targetRate) : result;
    }
}
