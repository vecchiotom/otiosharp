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

    /// <summary>Whether the two times differ by no more than <paramref name="delta"/> seconds.</summary>
    public bool AlmostEqual(RationalTime other, double delta = 0) =>
        Math.Abs(ValueRescaledTo(other.Rate) - other.Value) <= delta;

    public static RationalTime operator +(RationalTime left, RationalTime right) =>
        left.Rate < right.Rate
            ? new RationalTime(left.ValueRescaledTo(right.Rate) + right.Value, right.Rate)
            : new RationalTime(right.ValueRescaledTo(left.Rate) + left.Value, left.Rate);

    public static RationalTime operator -(RationalTime left, RationalTime right) =>
        left.Rate < right.Rate
            ? new RationalTime(left.ValueRescaledTo(right.Rate) - right.Value, right.Rate)
            : new RationalTime(left.Value - right.ValueRescaledTo(left.Rate), left.Rate);

    public static bool operator >(RationalTime left, RationalTime right) => left.Value / left.Rate > right.Value / right.Rate;

    public static bool operator >=(RationalTime left, RationalTime right) => left.Value / left.Rate >= right.Value / right.Rate;

    public static bool operator <(RationalTime left, RationalTime right) => !(left >= right);

    public static bool operator <=(RationalTime left, RationalTime right) => !(left > right);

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

    /// <summary>Whether the time or range lies inside this range.</summary>
    public bool Contains(TimeRange other, double epsilonSeconds = DefaultEpsilonSeconds)
    {
        var (thisStart, thisEnd, otherStart, otherEnd) = Seconds(other);
        return otherStart - thisStart >= epsilonSeconds && thisEnd - otherEnd >= epsilonSeconds;
    }

    /// <summary>Whether the range overlaps <paramref name="other"/>.</summary>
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
