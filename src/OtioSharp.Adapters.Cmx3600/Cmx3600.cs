using System.Text;
using System.Text.RegularExpressions;

namespace OtioSharp.Adapters.Cmx3600;

/// <summary>Reads and writes CMX 3600 edit decision lists as OtioSharp timelines. A port of the OpenTimelineIO cmx_3600 adapter.</summary>
public static class Cmx3600
{
    /// <summary>Reads EDL text. An <see cref="EdlParseException"/>, <see cref="EdlTimecodeException"/> or <see cref="OtioException"/> is thrown when the text cannot be read; nothing is skipped silently.</summary>
    public static Timeline ReadString(string edl, Cmx3600ReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(edl);
        var effective = options ?? new Cmx3600ReadOptions();
        if (!double.IsFinite(effective.Rate) || effective.Rate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), effective.Rate, "The rate must be a positive finite number.");
        }

        try
        {
            return new EdlParser(edl, effective.Rate, effective.IgnoreTimecodeMismatch).Timeline;
        }
        catch (RegexMatchTimeoutException error)
        {
            throw new EdlParseException("A line took too long to match and was refused.", error);
        }
    }

    /// <summary>Reads an EDL file, decoded as UTF-8 (a byte order mark selects the matching encoding).</summary>
    public static Timeline ReadFile(string path, Cmx3600ReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        return ReadString(File.ReadAllText(path, Encoding.UTF8), options);
    }

    /// <summary>Reads EDL text from a reader.</summary>
    public static Timeline Read(TextReader reader, Cmx3600ReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return ReadString(reader.ReadToEnd(), options);
    }

    /// <summary>Writes the first track of the timeline as EDL text. The timeline passed in is not modified.</summary>
    public static string Write(Timeline timeline, Cmx3600WriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        var effective = options ?? new Cmx3600WriteOptions();
        if (effective.ReelNameLength is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), effective.ReelNameLength, "The reel name length cannot be negative.");
        }

        if (effective.Rate is { } rate && !double.IsFinite(rate))
        {
            throw new ArgumentOutOfRangeException(nameof(options), rate, "The rate must be finite.");
        }

        var copy = (Timeline)timeline.Clone();
        try
        {
            return EdlWriter.Write(copy, effective);
        }
        catch (RegexMatchTimeoutException error)
        {
            throw new EdlNotSupportedException("A value took too long to match and was refused.", error);
        }
    }

    /// <summary>Writes the timeline as EDL text to a file, encoded as UTF-8 without a byte order mark.</summary>
    public static void WriteFile(Timeline timeline, string path, Cmx3600WriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        File.WriteAllText(path, Write(timeline, options), new UTF8Encoding(false));
    }
}
