// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Globalization;

namespace OtioSharp.Adapters.Fcpx;

internal static class FcpxTime
{
    internal static (string Total, string Rate) SplitFrameDuration(string frameDuration)
    {
        var parts = frameDuration.Split('/');
        if (parts.Length != 2)
        {
            throw new FcpxParseException("invalid-frame-duration", $"The frameDuration '{Text.Truncate(frameDuration)}' is not of the form n/ds.");
        }

        return (parts[0], parts[1].Replace("s", string.Empty));
    }

    internal static double FramesPerSecond(string frameDuration)
    {
        var (total, rate) = SplitFrameDuration(frameDuration);
        return PyNumbers.ParseFloat(rate, "frameDuration") / NonZero(PyNumbers.ParseFloat(total, "frameDuration"));
    }

    internal static int FrameRate(string frameDuration, int maxFrameRate)
    {
        var frameRate = FramesPerSecond(frameDuration);
        if (!double.IsFinite(frameRate) || frameRate < 1 || frameRate >= maxFrameRate + 1.0)
        {
            throw new FcpxParseException("invalid-frame-duration", $"The frameDuration '{Text.Truncate(frameDuration)}' gives a frame rate outside 1 to {maxFrameRate}.");
        }

        return (int)frameRate;
    }

    internal static long NumberOfFrames(string? timeValue, string frameDuration, long maxFrames)
    {
        if (timeValue is null or "0s")
        {
            return 0;
        }

        var frameRate = FramesPerSecond(frameDuration);
        var parts = timeValue.Split('/');
        if (parts.Length > 1)
        {
            if (parts.Length != 2)
            {
                throw new FcpxParseException("invalid-time", $"The time '{Text.Truncate(timeValue)}' is not of the form n/ds.");
            }

            var ratio = PyNumbers.ParseFloat(parts[0], "time") / NonZero(PyNumbers.ParseFloat(parts[1].Replace("s", string.Empty), "time"));
            return PyNumbers.Truncate(ratio * frameRate, maxFrames, "A time value");
        }

        var whole = PyNumbers.ParseInteger(parts[0].Replace("s", string.Empty), "time");
        return PyNumbers.Truncate(whole * frameRate, maxFrames, "A time value");
    }

    internal static RationalTime ToRationalTime(string? rationalNumber, int fps, long maxFrames)
    {
        if (rationalNumber is null or "0s")
        {
            return new RationalTime(0, fps);
        }

        var parts = rationalNumber.Split('/');
        double frames;
        if (parts.Length > 1)
        {
            var ratio = PyNumbers.ParseFloat(parts[0], "time") / NonZero(PyNumbers.ParseFloat(parts[1].Replace("s", string.Empty), "time"));
            frames = PyNumbers.Truncate(ratio * fps, maxFrames, "A time value");
        }
        else
        {
            frames = PyNumbers.Truncate(PyNumbers.ParseFloat(parts[0].Replace("s", string.Empty), "time") * fps, maxFrames, "A time value");
        }

        return new RationalTime(frames, fps);
    }

    internal static string FromRationalTime(RationalTime time, long maxFrames, bool exactRates = false) => Format(time.Value, time.Rate, maxFrames, wholeAsInteger: true, exactRates);

    internal static string CalculateRationalNumber(double duration, double rate, long maxFrames, bool exactRates = false) => Format(duration, rate, maxFrames, wholeAsInteger: false, exactRates);

    private static string Format(double value, double rate, long maxFrames, bool wholeAsInteger, bool exactRates)
    {
        if (!double.IsFinite(value) || !double.IsFinite(rate) || rate == 0 || Math.Abs(value) > maxFrames)
        {
            throw new FcpxLimitException("number-out-of-range", "A time value is not finite, has a zero rate, or is larger than the limit.");
        }

        if (Math.Abs(value / rate) > maxFrames)
        {
            throw new FcpxLimitException("number-out-of-range", "A time value is longer in seconds than the limit.");
        }

        if (Math.Truncate(value) == 0)
        {
            return "0s";
        }

        var snapped = ExactTime.SnapToFrame(value);
        if (exactRates && ExactTime.NtscNumeratorOf(rate) is { } ntsc && snapped == Math.Floor(snapped))
        {
            return ExactTime.FormatFrames(snapped, ntsc, wholeAsInteger);
        }

        var (numerator, denominator) = PyNumbers.LimitDenominator(value / rate);
        if (wholeAsInteger && denominator.IsOne)
        {
            return numerator.ToString(CultureInfo.InvariantCulture) + "s";
        }

        return numerator.ToString(CultureInfo.InvariantCulture) + "/" + denominator.ToString(CultureInfo.InvariantCulture) + "s";
    }

    private static double NonZero(double divisor) =>
        divisor == 0 ? throw new FcpxParseException("division-by-zero", "A time or frameDuration divides by zero.") : divisor;
}
