// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Globalization;
using System.Numerics;

namespace OtioSharp.Adapters.Fcpx;

internal static class PyNumbers
{
    private const int MaxNumberLength = 64;
    private const int MaxIntegerDigits = 18;

    internal static double ParseFloat(string text, string what)
    {
        var trimmed = text.Trim(' ', '\t', '\r', '\n');
        if (!IsFloatSyntax(trimmed) ||
            !double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            !double.IsFinite(value))
        {
            throw new FcpxParseException("invalid-number", $"{what}: '{Text.Truncate(text)}' is not a finite decimal number.");
        }

        return value;
    }

    internal static long ParseInteger(string text, string what)
    {
        var trimmed = text.Trim(' ', '\t', '\r', '\n');
        var digits = trimmed.Length > 0 && trimmed[0] is '+' or '-' ? trimmed[1..] : trimmed;
        if (digits.Length == 0 || trimmed.Length > MaxNumberLength || !digits.All(char.IsAsciiDigit))
        {
            throw new FcpxParseException("invalid-number", $"{what}: '{Text.Truncate(text)}' is not an integer.");
        }

        if (digits.Length > MaxIntegerDigits)
        {
            throw new FcpxLimitException("number-out-of-range", $"{what}: '{Text.Truncate(text)}' has too many digits.");
        }

        return long.Parse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    }

    internal static long Truncate(double value, long maxMagnitude, string what)
    {
        if (!double.IsFinite(value) || Math.Abs(value) >= (double)maxMagnitude)
        {
            throw new FcpxLimitException("number-out-of-range", $"{what} is outside the supported range.");
        }

        return (long)Math.Truncate(value);
    }

    internal static (BigInteger Numerator, BigInteger Denominator) LimitDenominator(double value, long maxDenominator = 1_000_000)
    {
        var bits = BitConverter.DoubleToInt64Bits(value);
        var negative = bits < 0;
        var exponent = (int)((bits >> 52) & 0x7FF);
        var mantissa = bits & 0xFFFFFFFFFFFFFL;
        if (exponent == 0)
        {
            exponent++;
        }
        else
        {
            mantissa |= 1L << 52;
        }

        exponent -= 1075;
        BigInteger numerator = mantissa;
        BigInteger denominator = 1;
        if (exponent > 0)
        {
            numerator <<= exponent;
        }
        else
        {
            denominator <<= -exponent;
        }

        var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        if (!divisor.IsZero)
        {
            numerator /= divisor;
            denominator /= divisor;
        }

        if (negative)
        {
            numerator = -numerator;
        }

        if (denominator <= maxDenominator)
        {
            return (numerator, denominator);
        }

        BigInteger p0 = 0, q0 = 1, p1 = 1, q1 = 0;
        BigInteger n = numerator, d = denominator;
        while (true)
        {
            var a = FloorDivide(n, d);
            var q2 = q0 + a * q1;
            if (q2 > maxDenominator)
            {
                break;
            }

            (p0, q0, p1, q1) = (p1, q1, p0 + a * p1, q2);
            (n, d) = (d, n - a * d);
        }

        var k = FloorDivide(maxDenominator - q0, q1);
        return 2 * d * (q0 + k * q1) <= denominator ? (p1, q1) : (p0 + k * p1, q0 + k * q1);
    }

    private static BigInteger FloorDivide(BigInteger dividend, BigInteger divisor)
    {
        var quotient = BigInteger.DivRem(dividend, divisor, out var remainder);
        return remainder.Sign != 0 && (remainder.Sign < 0) != (divisor.Sign < 0) ? quotient - 1 : quotient;
    }

    private static bool IsFloatSyntax(string text)
    {
        if (text.Length == 0 || text.Length > MaxNumberLength)
        {
            return false;
        }

        var index = 0;
        if (text[index] is '+' or '-')
        {
            index++;
        }

        var integerDigits = 0;
        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            index++;
            integerDigits++;
        }

        var fractionDigits = 0;
        if (index < text.Length && text[index] == '.')
        {
            index++;
            while (index < text.Length && char.IsAsciiDigit(text[index]))
            {
                index++;
                fractionDigits++;
            }
        }

        if (integerDigits + fractionDigits == 0)
        {
            return false;
        }

        if (index < text.Length && text[index] is 'e' or 'E')
        {
            index++;
            if (index < text.Length && text[index] is '+' or '-')
            {
                index++;
            }

            var exponentDigits = 0;
            while (index < text.Length && char.IsAsciiDigit(text[index]))
            {
                index++;
                exponentDigits++;
            }

            if (exponentDigits == 0)
            {
                return false;
            }
        }

        return index == text.Length;
    }
}
