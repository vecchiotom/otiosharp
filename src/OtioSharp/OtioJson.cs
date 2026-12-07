using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OtioSharp;

internal static class OtioJson
{
    internal static Dictionary<string, object?> ParseDictionary(string json)
    {
        try
        {
            var options = new JsonDocumentOptions { MaxDepth = OtioReadOptions.Default.MaxDepth };
            using var document = JsonDocument.Parse(QuoteNonFiniteNumbers(json), options);
            return (Dictionary<string, object?>)Convert(document.RootElement)!;
        }
        catch (JsonException error)
        {
            throw new OtioException(OtioReadOptions.NestingTooDeepCode, error.Message);
        }
    }

    internal static string Serialize(IDictionary<string, object?> dictionary)
    {
        var builder = new StringBuilder();
        WriteValue(builder, dictionary, 0);
        return builder.ToString();
    }

    private static object? Convert(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Null:
                return null;
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case JsonValueKind.String:
                return NonFiniteFromMarker(element.GetString()!);
            case JsonValueKind.Number:
                if (element.TryGetInt64(out var integer))
                {
                    return integer;
                }

                return element.TryGetUInt64(out var unsigned) ? unsigned : element.GetDouble();
            case JsonValueKind.Array:
                return element.EnumerateArray().Select(Convert).ToList();
            default:
                var dictionary = new Dictionary<string, object?>();
                foreach (var property in element.EnumerateObject())
                {
                    dictionary[property.Name] = Convert(property.Value);
                }

                return ConvertTyped(dictionary);
        }
    }

    private const string NaNMarker = "@@otio-nan";
    private const string PositiveInfinityMarker = "@@otio-inf";
    private const string NegativeInfinityMarker = "@@otio-ninf";

    private static object NonFiniteFromMarker(string text) => text switch
    {
        NaNMarker => double.NaN,
        PositiveInfinityMarker => double.PositiveInfinity,
        NegativeInfinityMarker => double.NegativeInfinity,
        _ => text,
    };

    private static string QuoteNonFiniteNumbers(string json)
    {
        var builder = new StringBuilder(json.Length);
        var index = 0;
        while (index < json.Length)
        {
            var current = json[index];
            if (current == '"')
            {
                var end = index + 1;
                while (end < json.Length && json[end] != '"')
                {
                    end += json[end] == '\\' ? 2 : 1;
                }

                builder.Append(json, index, Math.Min(end + 1, json.Length) - index);
                index = end + 1;
                continue;
            }

            if (TryMatch(json, index, "-Infinity", NegativeInfinityMarker, builder, ref index)
                || TryMatch(json, index, "Infinity", PositiveInfinityMarker, builder, ref index)
                || TryMatch(json, index, "-Inf", NegativeInfinityMarker, builder, ref index)
                || TryMatch(json, index, "Inf", PositiveInfinityMarker, builder, ref index)
                || TryMatch(json, index, "NaN", NaNMarker, builder, ref index))
            {
                continue;
            }

            builder.Append(current);
            index++;
        }

        return builder.ToString();
    }

    private static bool TryMatch(string json, int index, string token, string marker, StringBuilder builder, ref int position)
    {
        if (string.CompareOrdinal(json, index, token, 0, token.Length) != 0)
        {
            return false;
        }

        builder.Append('"').Append(marker).Append('"');
        position = index + token.Length;
        return true;
    }

    private static object ConvertTyped(Dictionary<string, object?> dictionary)
    {
        if (!dictionary.TryGetValue("OTIO_SCHEMA", out var schema) || schema is not string name)
        {
            return dictionary;
        }

        switch (name)
        {
            case "RationalTime.1" when TryNumber(dictionary, "value", out var value) && TryNumber(dictionary, "rate", out var rate):
                return new RationalTime(value, rate);
            case "TimeRange.1" when dictionary.GetValueOrDefault("start_time") is RationalTime start && dictionary.GetValueOrDefault("duration") is RationalTime duration:
                return new TimeRange(start, duration);
            case "TimeTransform.1" when dictionary.GetValueOrDefault("offset") is RationalTime offset && TryNumber(dictionary, "scale", out var scale) && TryNumber(dictionary, "rate", out var transformRate):
                return new TimeTransform(offset, scale, transformRate);
            default:
                return dictionary;
        }
    }

    private static bool TryNumber(Dictionary<string, object?> dictionary, string key, out double number)
    {
        number = 0;
        if (!dictionary.TryGetValue(key, out var value))
        {
            return false;
        }

        switch (value)
        {
            case long l:
                number = l;
                return true;
            case ulong u:
                number = u;
                return true;
            case double d:
                number = d;
                return true;
            default:
                return false;
        }
    }

    private static void WriteValue(StringBuilder builder, object? value, int depth)
    {
        if (depth > OtioReadOptions.Default.MaxDepth)
        {
            throw new OtioException(OtioReadOptions.NestingTooDeepCode, "The value nests too deeply or contains itself.");
        }

        switch (value)
        {
            case null:
                builder.Append("null");
                break;
            case bool flag:
                builder.Append(flag ? "true" : "false");
                break;
            case string text:
                builder.Append(JsonSerializer.Serialize(text));
                break;
            case int or long or short or byte or sbyte or ushort or uint or ulong:
                builder.Append(System.Convert.ToString(value, CultureInfo.InvariantCulture));
                break;
            case float or double or decimal:
                WriteDouble(builder, System.Convert.ToDouble(value, CultureInfo.InvariantCulture));
                break;
            case RationalTime time:
                WriteTime(builder, time);
                break;
            case TimeRange range:
                builder.Append("{\"OTIO_SCHEMA\":\"TimeRange.1\",\"start_time\":");
                WriteTime(builder, range.StartTime);
                builder.Append(",\"duration\":");
                WriteTime(builder, range.Duration);
                builder.Append('}');
                break;
            case TimeTransform transform:
                builder.Append("{\"OTIO_SCHEMA\":\"TimeTransform.1\",\"offset\":");
                WriteTime(builder, transform.Offset);
                builder.Append(",\"scale\":");
                WriteDouble(builder, transform.Scale);
                builder.Append(",\"rate\":");
                WriteDouble(builder, transform.Rate);
                builder.Append('}');
                break;
            case System.Collections.IDictionary dictionary:
                builder.Append('{');
                var first = true;
                foreach (System.Collections.DictionaryEntry entry in dictionary)
                {
                    if (!first)
                    {
                        builder.Append(',');
                    }

                    first = false;
                    builder.Append(JsonSerializer.Serialize((string)entry.Key));
                    builder.Append(':');
                    WriteValue(builder, entry.Value, depth + 1);
                }

                builder.Append('}');
                break;
            case System.Collections.IEnumerable sequence:
                builder.Append('[');
                var firstItem = true;
                foreach (var item in sequence)
                {
                    if (!firstItem)
                    {
                        builder.Append(',');
                    }

                    firstItem = false;
                    WriteValue(builder, item, depth + 1);
                }

                builder.Append(']');
                break;
            default:
                throw new NotSupportedException($"Metadata value of type {value.GetType().Name} is not supported.");
        }
    }

    private static void WriteTime(StringBuilder builder, RationalTime time)
    {
        builder.Append("{\"OTIO_SCHEMA\":\"RationalTime.1\",\"rate\":");
        WriteDouble(builder, time.Rate);
        builder.Append(",\"value\":");
        WriteDouble(builder, time.Value);
        builder.Append('}');
    }

    private static void WriteDouble(StringBuilder builder, double number)
    {
        if (!double.IsFinite(number))
        {
            builder.Append(double.IsNaN(number) ? "NaN" : number > 0 ? "Infinity" : "-Infinity");
            return;
        }

        var text = number.ToString("R", CultureInfo.InvariantCulture);
        builder.Append(text);
        if (text.IndexOfAny(['.', 'E', 'e']) < 0)
        {
            builder.Append(".0");
        }
    }
}
