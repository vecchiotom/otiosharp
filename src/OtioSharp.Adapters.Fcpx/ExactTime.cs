// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Globalization;
using System.Numerics;

namespace OtioSharp.Adapters.Fcpx;

internal readonly record struct FrameDuration(long Numerator, long Denominator)
{
    internal double Rate => (double)Denominator / Numerator;
}

internal readonly record struct FormatClock(int LegacyRate, FrameDuration? Exact)
{
    internal RationalTime Parse(string? text, long maxFrames) =>
        Exact is { } exact ? ExactTime.ToRationalTime(text, exact, maxFrames) : FcpxTime.ToRationalTime(text, LegacyRate, maxFrames);
}

internal static class ExactTime
{
    private const double RelativeTolerance = 1e-9;
    private const double SnapFrames = 1e-6;
    private static readonly long[] NtscNumerators = [24000, 30000, 60000, 120000];

    internal static long? NtscNumeratorOf(double rate)
    {
        if (!double.IsFinite(rate) || rate <= 0)
        {
            return null;
        }

        foreach (var numerator in NtscNumerators)
        {
            var target = numerator / 1001.0;
            if (Math.Abs(rate - target) <= target * RelativeTolerance)
            {
                return numerator;
            }
        }

        return null;
    }

    internal static double CanonicalNtscRate(long numerator) => numerator / 1001.0;

    internal static double SnapToFrame(double frames)
    {
        var rounded = Math.Round(frames);
        return Math.Abs(frames - rounded) < SnapFrames ? rounded : frames;
    }

    internal static FrameDuration ParseFrameDuration(string frameDuration, long maxFrameRate)
    {
        var (total, rate) = FcpxTime.SplitFrameDuration(frameDuration);
        var numerator = PyNumbers.ParseInteger(total, "frameDuration");
        var denominator = PyNumbers.ParseInteger(rate, "frameDuration");
        if (numerator == 0)
        {
            throw new FcpxParseException("division-by-zero", "A time or frameDuration divides by zero.");
        }

        if (numerator < 0 || denominator <= 0)
        {
            throw new FcpxParseException("invalid-frame-duration", $"The frameDuration '{Text.Truncate(frameDuration)}' is not a positive rational.");
        }

        var duration = new FrameDuration(numerator, denominator);
        var framesPerSecond = duration.Rate;
        if (!double.IsFinite(framesPerSecond) || framesPerSecond < 1 || framesPerSecond > maxFrameRate)
        {
            throw new FcpxParseException("invalid-frame-duration", $"The frameDuration '{Text.Truncate(frameDuration)}' gives a frame rate outside 1 to {maxFrameRate}.");
        }

        return duration;
    }

    internal static (BigInteger Numerator, BigInteger Denominator) Seconds(string? text)
    {
        if (text is null or "0s")
        {
            return (0, 1);
        }

        var parts = text.Split('/');
        if (parts.Length > 2)
        {
            throw new FcpxParseException("invalid-time", $"The time '{Text.Truncate(text)}' is not of the form n/ds.");
        }

        var numerator = PyNumbers.ParseInteger(parts.Length == 2 ? parts[0] : StripSeconds(parts[0]), "time");
        if (parts.Length == 1)
        {
            return (numerator, 1);
        }

        var denominator = PyNumbers.ParseInteger(StripSeconds(parts[1]), "time");
        if (denominator == 0)
        {
            throw new FcpxParseException("division-by-zero", "A time or frameDuration divides by zero.");
        }

        return denominator < 0 ? (-(BigInteger)numerator, -(BigInteger)denominator) : (numerator, denominator);
    }

    internal static RationalTime ToRationalTime(string? text, FrameDuration frameDuration, long maxFrames)
    {
        var (numerator, denominator) = Seconds(text);
        return FromSeconds(numerator, denominator, frameDuration, maxFrames);
    }

    internal static RationalTime FromSeconds(BigInteger numerator, BigInteger denominator, FrameDuration frameDuration, long maxFrames)
    {
        var frameNumerator = numerator * frameDuration.Denominator;
        var frameDenominator = denominator * frameDuration.Numerator;
        var divisor = BigInteger.GreatestCommonDivisor(frameNumerator, frameDenominator);
        if (!divisor.IsZero)
        {
            frameNumerator /= divisor;
            frameDenominator /= divisor;
        }

        if (BigInteger.Abs(frameNumerator) >= maxFrames * frameDenominator)
        {
            throw new FcpxLimitException("number-out-of-range", "A time value is outside the supported range.");
        }

        var frames = frameDenominator.IsOne ? (double)frameNumerator : (double)frameNumerator / (double)frameDenominator;
        return new RationalTime(frames, frameDuration.Rate);
    }

    internal static string FormatFrames(double value, long numerator, bool wholeAsInteger)
    {
        var (seconds, denominator) = (new BigInteger(value) * 1001, new BigInteger(numerator));
        var divisor = BigInteger.GreatestCommonDivisor(seconds, denominator);
        seconds /= divisor;
        denominator /= divisor;
        if (wholeAsInteger && denominator.IsOne)
        {
            return seconds.ToString(CultureInfo.InvariantCulture) + "s";
        }

        return seconds.ToString(CultureInfo.InvariantCulture) + "/" + denominator.ToString(CultureInfo.InvariantCulture) + "s";
    }

    private static string StripSeconds(string text)
    {
        var trimmed = text.Trim(' ', '\t', '\r', '\n');
        return trimmed.EndsWith('s') ? trimmed[..^1] : trimmed;
    }
}
