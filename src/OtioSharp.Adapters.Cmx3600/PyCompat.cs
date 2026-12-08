// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Globalization;
using System.Text.RegularExpressions;
using System.Text;

namespace OtioSharp.Adapters.Cmx3600;

internal static class PyCompat
{
    private static readonly char[] LineBreaks = ['\n', '\r', '\v', '\f', '\u001c', '\u001d', '\u001e', '\u0085', '\u2028', '\u2029'];

    internal static List<string> SplitLines(string text) => EnumerateLines(text).ToList();

    internal static IEnumerable<string> EnumerateLines(string text)
    {
        var start = 0;
        while (start < text.Length)
        {
            var end = text.IndexOfAny(LineBreaks, start);
            if (end < 0)
            {
                yield return text[start..];
                yield break;
            }

            yield return text[start..end];
            start = text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? end + 2 : end + 1;
        }
    }

    internal static string Basename(string path) => path[(path.LastIndexOf('/') + 1)..];

    internal static (string Head, string Tail) SplitPath(string path)
    {
        var cut = path.LastIndexOf('/') + 1;
        var head = path[..cut];
        var tail = path[cut..];
        if (head.Length > 0 && head.Trim('/').Length > 0)
        {
            head = head.TrimEnd('/');
        }

        return (head, tail);
    }

    internal static string StripExtension(string path)
    {
        var slash = path.LastIndexOf('/');
        var dot = path.LastIndexOf('.');
        if (dot <= slash)
        {
            return path;
        }

        var index = slash + 1;
        while (index < dot && path[index] == '.')
        {
            index++;
        }

        return index < dot ? path[..dot] : path;
    }

    internal static string FlipWindowsSlashes(string path) => path.Replace('\\', '/');

    internal static string ZeroPad(long value, int width)
    {
        var digits = Math.Abs(value).ToString(CultureInfo.InvariantCulture);
        var sign = value < 0 ? "-" : string.Empty;
        return sign + digits.PadLeft(Math.Max(0, width - sign.Length), '0');
    }

    internal static Regex Compile(string pattern) =>
        new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    internal static long ParseAsciiNumber(string digits, string what)
    {
        if (digits.Length == 0 || digits.Length > MaxNumberDigits || !digits.All(character => character is >= '0' and <= '9'))
        {
            throw new EdlParseException($"The {what} must be at most {MaxNumberDigits} ASCII digits.");
        }

        return long.Parse(digits, CultureInfo.InvariantCulture);
    }

    internal const int MaxNumberDigits = 18;

    internal const int MaxLineLength = 8192;

    internal static bool IsAsciiDigit(char character) => character is >= '0' and <= '9';

    internal static void RejectLineBreaks(string? value, string field, bool allowTab = true)
    {
        if (value is null)
        {
            return;
        }

        foreach (var character in value)
        {
            if (character is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029' || (char.IsControl(character) && !(allowTab && character == '\t')))
            {
                throw new EdlNotSupportedException(
                    $"The {field} contains a line break or control character (U+{(int)character:X4}) that would corrupt the EDL.");
            }
        }
    }

    internal static bool TryParseFloat(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    internal static string FloatRepr(double value)
    {
        if (double.IsNaN(value))
        {
            return "nan";
        }

        if (double.IsInfinity(value))
        {
            return value > 0 ? "inf" : "-inf";
        }

        if (value == 0)
        {
            return double.IsNegative(value) ? "-0.0" : "0.0";
        }

        var shortest = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
        var exponent = 0;
        var exponentIndex = shortest.IndexOfAny(['E', 'e']);
        if (exponentIndex >= 0)
        {
            exponent = int.Parse(shortest[(exponentIndex + 1)..], CultureInfo.InvariantCulture);
            shortest = shortest[..exponentIndex];
        }

        var dot = shortest.IndexOf('.');
        var integerPart = dot < 0 ? shortest : shortest[..dot];
        var fractionPart = dot < 0 ? string.Empty : shortest[(dot + 1)..];
        var digits = integerPart + fractionPart;
        var pointPosition = integerPart.Length + exponent;
        var leading = digits.Length - digits.TrimStart('0').Length;
        digits = digits[leading..];
        pointPosition -= leading;
        digits = digits.TrimEnd('0');
        var scientific = pointPosition - 1;
        var sign = value < 0 ? "-" : string.Empty;
        if (scientific is >= -4 and < 16)
        {
            if (pointPosition <= 0)
            {
                return sign + "0." + new string('0', -pointPosition) + digits;
            }

            if (pointPosition >= digits.Length)
            {
                return sign + digits + new string('0', pointPosition - digits.Length) + ".0";
            }

            return sign + digits[..pointPosition] + "." + digits[pointPosition..];
        }

        var mantissa = digits.Length > 1 ? digits[..1] + "." + digits[1..] : digits;
        var exponentSign = scientific < 0 ? "-" : "+";
        return sign + mantissa + "e" + exponentSign + Math.Abs(scientific).ToString("00", CultureInfo.InvariantCulture);
    }

    internal static string FormatValue(object? value) => value switch
    {
        null => "None",
        bool flag => flag ? "True" : "False",
        string text => text,
        double number => FloatRepr(number),
        float number => FloatRepr(number),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    internal static bool IsTruthy(object? value) => value switch
    {
        null => false,
        bool flag => flag,
        string text => text.Length > 0,
        long number => number != 0,
        ulong number => number != 0,
        double number => number != 0,
        System.Collections.ICollection collection => collection.Count > 0,
        _ => true,
    };
}
