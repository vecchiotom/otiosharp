// Derived from the OpenTimelineIO cmx_3600 adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;

namespace OtioSharp.Adapters.Cmx3600;

/// <summary>Reads and writes CMX 3600 edit decision lists as OtioSharp timelines. A port of the OpenTimelineIO cmx_3600 adapter.</summary>
public static class Cmx3600
{
    /// <summary>Reads EDL text. An <see cref="EdlParseException"/>, <see cref="EdlTimecodeException"/> or <see cref="OtioException"/> is thrown when the text cannot be read or exceeds a read limit (see <see cref="EdlParseException.Limit"/>). Text larger than <see cref="Cmx3600ReadOptions.MaxBytes"/> is refused before it is split.</summary>
    public static Timeline ReadString(string edl, Cmx3600ReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(edl);
        var effective = Validate(options);
        if (ByteCount(edl, effective) > effective.MaxBytes)
        {
            throw TooLarge(effective);
        }

        return Parse(edl, effective);
    }

    /// <summary>Reads an EDL file, decoded as UTF-8 (a byte order mark selects the matching encoding; invalid bytes are refused unless <see cref="Cmx3600ReadOptions.InvalidBytes"/> says otherwise). The size is checked against <see cref="Cmx3600ReadOptions.MaxBytes"/> while reading, never loading more than the limit.</summary>
    public static Timeline ReadFile(string path, Cmx3600ReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return ReadStream(stream, options);
    }

    /// <summary>Reads EDL text from a stream, decoded as UTF-8, reading at most <see cref="Cmx3600ReadOptions.MaxBytes"/> bytes.</summary>
    public static Timeline ReadStream(Stream stream, Cmx3600ReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var effective = Validate(options);
        using var buffer = new MemoryStream(InitialCapacity(stream, effective));
        var chunk = new byte[81920];
        int read;
        while ((read = ReadChunk(() => stream.Read(chunk, 0, chunk.Length))) > 0)
        {
            if (buffer.Length + read > effective.MaxBytes)
            {
                throw TooLarge(effective);
            }

            buffer.Write(chunk, 0, read);
        }

        return Parse(Decode(buffer.GetBuffer(), (int)buffer.Length, effective), effective);
    }

    private static int InitialCapacity(Stream stream, Cmx3600ReadOptions options)
    {
        try
        {
            return stream.CanSeek ? (int)Math.Clamp(stream.Length - stream.Position, 0, Math.Min(options.MaxBytes, 1024 * 1024)) : 0;
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or NotSupportedException)
        {
            return 0;
        }
    }

    private static long ByteCount(string text, Cmx3600ReadOptions options)
    {
        try
        {
            return new UTF8Encoding(false, options.InvalidBytes == EdlInvalidBytes.Refuse).GetByteCount(text);
        }
        catch (EncoderFallbackException error)
        {
            throw InvalidText(error);
        }
    }

    private static string Decode(byte[] bytes, int length, Cmx3600ReadOptions options)
    {
        var strict = options.InvalidBytes == EdlInvalidBytes.Refuse;
        var skip = 0;
        Encoding encoding;
        if (length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0 && bytes[3] == 0)
        {
            (encoding, skip) = (new UTF32Encoding(false, false, strict), 4);
        }
        else if (length >= 4 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0xFE && bytes[3] == 0xFF)
        {
            (encoding, skip) = (new UTF32Encoding(true, false, strict), 4);
        }
        else if (length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            (encoding, skip) = (new UnicodeEncoding(false, false, strict), 2);
        }
        else if (length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            (encoding, skip) = (new UnicodeEncoding(true, false, strict), 2);
        }
        else
        {
            skip = length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            encoding = new UTF8Encoding(false, strict);
        }

        try
        {
            return encoding.GetString(bytes, skip, length - skip);
        }
        catch (DecoderFallbackException error)
        {
            throw InvalidText(error);
        }
    }

    private static EdlParseException InvalidText(Exception error) =>
        new("The EDL is not valid text: " + error.Message + " Set Cmx3600ReadOptions.InvalidBytes to Replace to read it anyway.", EdlLimit.InvalidText, error);

    /// <summary>Reads EDL text from a reader, refusing more than <see cref="Cmx3600ReadOptions.MaxBytes"/> characters.</summary>
    public static Timeline Read(TextReader reader, Cmx3600ReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var effective = Validate(options);
        var text = new StringBuilder();
        var chunk = new char[81920];
        int read;
        while ((read = ReadChunk(() => reader.Read(chunk, 0, chunk.Length))) > 0)
        {
            if (text.Length + read > effective.MaxBytes)
            {
                throw TooLarge(effective);
            }

            text.Append(chunk, 0, read);
        }

        return ReadString(text.ToString(), effective);
    }

    private static Cmx3600ReadOptions Validate(Cmx3600ReadOptions? options)
    {
        var effective = options ?? new Cmx3600ReadOptions();
        if (!double.IsFinite(effective.Rate) || effective.Rate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), effective.Rate, "The rate must be a positive finite number.");
        }

        if (effective.MaxBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), effective.MaxBytes, "MaxBytes must be positive.");
        }

        if (effective.MaxEvents <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), effective.MaxEvents, "MaxEvents must be positive.");
        }

        RequirePositive(effective.MaxCommentLines, nameof(effective.MaxCommentLines), options);
        RequirePositive(effective.MaxCommentLinesPerEvent, nameof(effective.MaxCommentLinesPerEvent), options);
        RequirePositive(effective.MaxMarkers, nameof(effective.MaxMarkers), options);
        RequirePositive(effective.MaxMarkersPerEvent, nameof(effective.MaxMarkersPerEvent), options);
        RequirePositive(effective.MaxObjects, nameof(effective.MaxObjects), options);
        return effective;
    }

    private static void RequirePositive(long value, string name, Cmx3600ReadOptions? options)
    {
        if (value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), value, name + " must be positive.");
        }
    }

    private static int ReadChunk(Func<int> read)
    {
        try
        {
            return read();
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or NotSupportedException)
        {
            throw new EdlParseException("The EDL could not be read from the stream or reader: " + error.Message, error);
        }
    }

    private static EdlParseException TooLarge(Cmx3600ReadOptions options) =>
        new($"The EDL is larger than the limit of {options.MaxBytes} bytes.", EdlLimit.MaxBytes);

    private static Timeline Parse(string edl, Cmx3600ReadOptions options)
    {
        try
        {
            return new EdlParser(edl, options).Timeline;
        }
        catch (RegexMatchTimeoutException error)
        {
            throw new EdlParseException("A line took too long to match and was refused.", error);
        }
    }

    /// <summary>Writes the first track of the timeline as EDL text. The timeline passed in is not modified. Every child of <c>Tracks</c> must be a <see cref="Track"/>, and the timeline must hold exactly one enabled Video track and at most two enabled Audio tracks; otherwise <see cref="EdlNotSupportedException"/> is thrown. Only the first child of <c>Tracks</c> is written, so put the video track first. A null timeline throws <see cref="ArgumentNullException"/>. The writer reads the timeline directly and makes no copy unless the style is Premiere or the first track holds a transition, so the caller must not modify the timeline from another thread during the call: the native lock keeps that memory-safe, but the output may mix old and new values or an exception may be raised.</summary>
    public static string Write(Timeline timeline, Cmx3600WriteOptions? options = null) =>
        WriteText(timeline, options, false);

    internal static string WriteText(Timeline timeline, Cmx3600WriteOptions? options, bool forceCopy)
    {
        var prepared = Prepare(timeline, options, forceCopy);
        using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        Render(prepared, output);
        return output.ToString();
    }

    private static void Render(PreparedEdl prepared, TextWriter output)
    {
        try
        {
            prepared.WriteTo(output);
        }
        catch (RegexMatchTimeoutException error)
        {
            throw new EdlNotSupportedException("A value took too long to match and was refused.", error);
        }
        catch (InvalidCastException error)
        {
            throw new EdlNotSupportedException("The timeline contains an object whose schema OtioSharp does not model.", error);
        }
    }

    private static PreparedEdl Prepare(Timeline timeline, Cmx3600WriteOptions? options, bool forceCopy = false)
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

        if (effective.MaxEvents <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), effective.MaxEvents, "MaxEvents must be positive.");
        }

        if (effective.MaxFallbackChildren <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), effective.MaxFallbackChildren, "MaxFallbackChildren must be positive.");
        }

        var copy = forceCopy || EdlWriter.NeedsPrivateCopy(timeline, effective.Style) ? (Timeline)timeline.Clone() : timeline;
        try
        {
            return EdlWriter.Prepare(copy, effective);
        }
        catch (RegexMatchTimeoutException error)
        {
            throw new EdlNotSupportedException("A value took too long to match and was refused.", error);
        }
        catch (InvalidCastException error)
        {
            throw new EdlNotSupportedException("The timeline contains an object whose schema OtioSharp does not model.", error);
        }
    }

    /// <summary>Writes the timeline as EDL text to a file, encoded as UTF-8 without a byte order mark, through a temporary file in the same directory that replaces the destination when the write completes. The text is rendered into the temporary file as it is produced; every refusal and limit is checked before the temporary file is created, so a refused write leaves the destination and the directory unchanged. The destination is replaced, not written through: a symbolic link at the path is replaced by the new file and its target is left alone. The new file takes the permissions of the file it replaces without the set-user-ID, set-group-ID and sticky bits and without group or other write permission, or owner-only (0600) when there was none or the path is a symbolic link; on Windows it inherits the permissions of the directory. An <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> is thrown when the destination cannot be replaced, for example when it is a directory or is locked, and the original is then left as it was. The writer reads the timeline directly and makes no copy unless the style is Premiere or the first track holds a transition, so the caller must not modify the timeline from another thread during the call: the native lock keeps that memory-safe, but the output may mix old and new values or an exception may be raised.</summary>
    public static void WriteFile(Timeline timeline, string path, Cmx3600WriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        var prepared = Prepare(timeline, options);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        try
        {
            var create = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
            {
                create.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new StreamWriter(temporary, new UTF8Encoding(false), create))
            {
                Render(prepared, stream);
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temporary, ReplacementMode(path));
            }

            File.Move(temporary, path, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    [UnsupportedOSPlatform("windows")]
    private static UnixFileMode ReplacementMode(string path)
    {
        const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        const UnixFileMode Ceiling = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        var info = new FileInfo(path);
        if (info.LinkTarget is not null || !info.Exists)
        {
            return OwnerOnly;
        }

        return File.GetUnixFileMode(path) & Ceiling;
    }
}
