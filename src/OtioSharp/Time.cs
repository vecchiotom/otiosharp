using System.Runtime.InteropServices;

namespace OtioSharp;

/// <summary>Controls drop-frame handling when formatting timecode.</summary>
public enum DropFrameMode
{
    InferFromRate = -1,
    ForceNo = 0,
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

    public static RationalTime Zero => new(0, 1);

    public double ToSeconds() => ValueRescaledTo(1);

    public double ValueRescaledTo(double newRate) => newRate == Rate ? Value : Value * newRate / Rate;

    public RationalTime RescaledTo(double newRate) => new(ValueRescaledTo(newRate), newRate);

    public RationalTime RescaledTo(RationalTime other) => RescaledTo(other.Rate);

    public static RationalTime FromSeconds(double seconds) => new(seconds, 1);

    public static RationalTime FromFrames(double frame, double rate) => new(frame, rate);

    public int ToFrames() => (int)Value;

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

    public static RationalTime DurationFromStartEndTime(RationalTime start, RationalTime endExclusive) =>
        endExclusive.Rate == start.Rate
            ? new RationalTime(endExclusive.Value - start.Value, start.Rate)
            : new RationalTime(endExclusive.ValueRescaledTo(start.Rate) - start.Value, start.Rate);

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

    public RationalTime EndTimeExclusive => Duration + StartTime.RescaledTo(Duration);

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

    public static TimeRange FromStartEndTime(RationalTime start, RationalTime endExclusive) =>
        new(start, RationalTime.DurationFromStartEndTime(start, endExclusive));

    public TimeRange ExtendedBy(TimeRange other)
    {
        var start = StartTime < other.StartTime ? StartTime : other.StartTime;
        var end = EndTimeExclusive > other.EndTimeExclusive ? EndTimeExclusive : other.EndTimeExclusive;
        return FromStartEndTime(start, end);
    }

    public bool Contains(RationalTime time) => StartTime <= time && time < EndTimeExclusive;

    public bool Contains(TimeRange other, double epsilonSeconds = DefaultEpsilonSeconds)
    {
        var (thisStart, thisEnd, otherStart, otherEnd) = Seconds(other);
        return otherStart - thisStart >= epsilonSeconds && thisEnd - otherEnd >= epsilonSeconds;
    }

    public bool Overlaps(TimeRange other, double epsilonSeconds = DefaultEpsilonSeconds)
    {
        var (thisStart, thisEnd, otherStart, otherEnd) = Seconds(other);
        return otherStart - thisStart >= epsilonSeconds && thisEnd - otherStart >= epsilonSeconds && otherEnd - thisEnd >= epsilonSeconds;
    }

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
    public RationalTime AppliedTo(RationalTime time)
    {
        var result = new RationalTime(time.Value * Scale, time.Rate) + Offset;
        var targetRate = Rate > 0 ? Rate : time.Rate;
        return targetRate > 0 ? result.RescaledTo(targetRate) : result;
    }
}
