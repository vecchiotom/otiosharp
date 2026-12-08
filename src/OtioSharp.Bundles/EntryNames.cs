using System.Globalization;
using System.Text;

namespace OtioSharp.Bundles;

internal static class EntryNames
{
    internal const int MaxNameBytes = 1024;
    internal const int MaxSegmentBytes = 255;

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.Ordinal)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "COM\u00B9", "COM\u00B2", "COM\u00B3", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private const string ForbiddenCharacters = ":*?\"<>|\\";

    internal static string[] SplitPath(string name, bool allowDirectoryMarker, out bool isDirectory, int maxNameBytes = MaxNameBytes)
    {
        isDirectory = false;
        if (string.IsNullOrEmpty(name))
        {
            throw Unsafe(name, "the name is empty");
        }

        if (Encoding.UTF8.GetByteCount(name) > maxNameBytes)
        {
            throw Unsafe(name, $"the name is longer than {maxNameBytes} bytes");
        }

        if (name[0] == '/')
        {
            throw Unsafe(name, "the path is absolute");
        }

        var trimmed = name;
        if (name[^1] == '/')
        {
            if (!allowDirectoryMarker)
            {
                throw Unsafe(name, "the path ends with a separator");
            }

            isDirectory = true;
            trimmed = name[..^1];
        }

        var segments = trimmed.Split('/');
        foreach (var segment in segments)
        {
            ValidateSegment(name, segment);
        }

        return segments;
    }

    internal static string ValidateFileName(string name)
    {
        var segments = SplitPath(name, false, out _);
        if (segments.Length != 1)
        {
            throw Unsafe(name, "the file name contains a separator");
        }

        return name;
    }

    internal static string Key(string name) =>
        name.Normalize(NormalizationForm.FormC).ToUpperInvariant();

    internal static string Escape(string fileName)
    {
        var builder = new StringBuilder(fileName.Length);
        foreach (var rune in fileName.EnumerateRunes())
        {
            if (rune.Value is '%' or '?' or '#')
            {
                foreach (var value in Encoding.UTF8.GetBytes(rune.ToString()))
                {
                    builder.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
                }
            }
            else
            {
                builder.Append(rune.ToString());
            }
        }

        return builder.ToString();
    }

    internal static bool IsReservedDeviceName(string fileName)
    {
        var dot = fileName.IndexOf('.', StringComparison.Ordinal);
        var stem = dot >= 0 ? fileName[..dot] : fileName;
        return ReservedDeviceNames.Contains(stem.TrimEnd(' ').ToUpperInvariant());
    }

    private static void ValidateSegment(string name, string segment)
    {
        if (segment.Length == 0)
        {
            throw Unsafe(name, "the path has an empty segment");
        }

        if (segment is "." or "..")
        {
            throw Unsafe(name, "the path contains a '.' or '..' segment");
        }

        if (Encoding.UTF8.GetByteCount(segment) > MaxSegmentBytes)
        {
            throw Unsafe(name, $"a path segment is longer than {MaxSegmentBytes} bytes");
        }

        if (segment[^1] is ' ' or '.')
        {
            throw Unsafe(name, "a path segment ends with a space or a dot");
        }

        foreach (var rune in segment.EnumerateRunes())
        {
            if (rune == Rune.ReplacementChar)
            {
                throw Unsafe(name, "the name is not valid Unicode");
            }

            if (rune.Value < 0x20 || rune.Value == 0x7F || (rune.Value < 0x80 && ForbiddenCharacters.Contains((char)rune.Value)))
            {
                throw Unsafe(name, "the name contains a control character, a backslash or one of : * ? \" < > |");
            }

            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                throw Unsafe(name, "the name contains a control or formatting character");
            }
        }

        var stem = segment;
        var dot = segment.IndexOf('.', StringComparison.Ordinal);
        if (dot >= 0)
        {
            stem = segment[..dot];
        }

        if (ReservedDeviceNames.Contains(stem.TrimEnd(' ').ToUpperInvariant()))
        {
            throw Unsafe(name, "the name is a reserved Windows device name");
        }
    }

    private static BundleUnsafePathException Unsafe(string? name, string reason) =>
        new($"Unsafe bundle path '{Printable(name)}': {reason}.");

    internal static string Printable(string? text)
    {
        if (text is null)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var character in text.Length > 120 ? text[..120] : text)
        {
            builder.Append(char.IsControl(character) ? '?' : character);
        }

        return builder.ToString();
    }
}
