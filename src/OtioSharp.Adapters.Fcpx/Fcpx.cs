// Derived from the OpenTimelineIO fcpx_xml adapter, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.Text;

namespace OtioSharp.Adapters.Fcpx;

/// <summary>Reads and writes Final Cut Pro X (FCPXML) documents as OtioSharp objects. A port of the OpenTimelineIO fcpx_xml adapter.</summary>
public static class Fcpx
{
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Reads FCPXML text. A document with a library or event yields a <see cref="SerializableCollection"/> of timelines, one with a project yields a <see cref="Timeline"/>, and a document with only clips yields a <see cref="SerializableCollection"/> of clips and compound clips, as upstream does. Every failure of the document or of its limits is an <see cref="FcpxException"/>; a null argument throws <see cref="ArgumentNullException"/> and an option outside its valid range throws <see cref="ArgumentOutOfRangeException"/>.</summary>
    public static OtioObject ReadString(string text, FcpxReadOptions? options = null) => ReadString(text, options, out _);

    /// <summary>Reads FCPXML text and reports the element names skipped when <see cref="FcpxReadOptions.UnsupportedElements"/> is <see cref="FcpxUnsupportedElements.Drop"/>.</summary>
    public static OtioObject ReadString(string text, FcpxReadOptions? options, out IReadOnlyList<FcpxDroppedElement> dropped)
    {
        ArgumentNullException.ThrowIfNull(text);
        var effective = Validate(options);
        return Convert(XmlLoader.LoadString(text, effective), effective, out dropped);
    }

    /// <summary>Reads FCPXML from a stream, at most <see cref="FcpxReadOptions.MaxBytes"/> bytes, which must be UTF-8 or UTF-16 with a byte order mark.</summary>
    public static OtioObject ReadStream(Stream stream, FcpxReadOptions? options = null) => ReadStream(stream, options, out _);

    /// <summary>Reads FCPXML from a stream and reports the element names skipped in drop mode.</summary>
    public static OtioObject ReadStream(Stream stream, FcpxReadOptions? options, out IReadOnlyList<FcpxDroppedElement> dropped)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var effective = Validate(options);
        return Convert(XmlLoader.LoadStream(stream, effective), effective, out dropped);
    }

    /// <summary>Reads an FCPXML file. The file is opened once and read with a bounded buffer. Media URLs inside the document are data and are never opened.</summary>
    public static OtioObject ReadFile(string path, FcpxReadOptions? options = null) => ReadFile(path, options, out _);

    /// <summary>Reads an FCPXML file and reports the element names skipped in drop mode.</summary>
    public static OtioObject ReadFile(string path, FcpxReadOptions? options, out IReadOnlyList<FcpxDroppedElement> dropped)
    {
        ArgumentNullException.ThrowIfNull(path);
        var effective = Validate(options);
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new FcpxParseException("io-error", "The file could not be opened: " + Text.Truncate(error.Message), error);
        }

        using (stream)
        {
            return Convert(XmlLoader.LoadStream(stream, effective), effective, out dropped);
        }
    }

    /// <summary>The single <see cref="Timeline"/> in the result of a read: the root itself, or the only timeline inside a collection. Throws <see cref="FcpxParseException"/> when there is none or several.</summary>
    public static Timeline AsTimeline(OtioObject root)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (root is Timeline timeline)
        {
            return timeline;
        }

        var all = FcpxWriter.Descendants(root).OfType<Timeline>().ToList();
        return all.Count == 1
            ? all[0]
            : throw new FcpxParseException("not-one-timeline", $"The document holds {all.Count} timelines, not exactly one.");
    }

    /// <summary>Writes a <see cref="Timeline"/>, or every timeline inside a <see cref="SerializableCollection"/>, as FCPXML version 1.8, laid out as upstream does. Constructs the format cannot express are refused with an <see cref="FcpxUnsupportedException"/>, never dropped silently. The timeline is not modified and no media is opened.</summary>
    public static string Write(OtioObject root, FcpxWriteOptions? options = null)
    {
        string? text = null;
        RunWriter(root, options, writer => text = writer.ToXml());
        return text!;
    }

    private static void RunWriter(OtioObject root, FcpxWriteOptions? options, Action<FcpxWriter> run)
    {
        ArgumentNullException.ThrowIfNull(root);
        var effective = options ?? FcpxWriteOptions.Default;
        effective.Validate();
        try
        {
            run(new FcpxWriter(root, effective));
        }
        catch (OtioException error)
        {
            throw new FcpxUnsupportedException("otio-error", "The timeline could not be evaluated: " + Text.Truncate(error.Message), error);
        }
        catch (InvalidCastException error)
        {
            throw new FcpxUnsupportedException("unsupported-input", "The timeline contains an object whose schema OtioSharp does not model.", error);
        }
        catch (OverflowException error)
        {
            throw new FcpxLimitException("number-out-of-range", "A time value is outside the supported range.", error);
        }
    }

    /// <summary>Writes FCPXML to a file as UTF-8 without a byte order mark, through a temporary file in the same directory that replaces the destination when the write completes. Nothing is written when the timeline is refused, and a refused write leaves the destination and the directory unchanged. The destination is replaced, not written through: a symbolic link at the path is replaced by the new file. The new file takes the permissions of the file it replaces without the set-user-ID, set-group-ID and sticky bits and without group or other write permission, or owner-only (0600) when there was none or the path is a symbolic link; on Windows it inherits the permissions of the directory.</summary>
    public static void WriteFile(OtioObject root, string path, FcpxWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        try
        {
            RunWriter(root, options, writer =>
            {
                var create = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
                if (!OperatingSystem.IsWindows())
                {
                    create.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                }

                using (var stream = new StreamWriter(temporary, Utf8, create))
                {
                    writer.WriteTo(stream);
                }

                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(temporary, ReplacementMode(path));
                }
            });
            File.Move(temporary, path, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static UnixFileMode ReplacementMode(string path)
    {
        const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        const UnixFileMode Ceiling = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        var info = new FileInfo(path);
        if (OperatingSystem.IsWindows() || info.LinkTarget is not null || !info.Exists)
        {
            return OwnerOnly;
        }

        return File.GetUnixFileMode(path) & Ceiling;
    }

    private static FcpxReadOptions Validate(FcpxReadOptions? options)
    {
        var effective = options ?? FcpxReadOptions.Default;
        effective.Validate();
        return effective;
    }

    private static OtioObject Convert(XElem root, FcpxReadOptions options, out IReadOnlyList<FcpxDroppedElement> dropped)
    {
        try
        {
            var reader = new FcpxReader(root, options);
            var found = FcpxReader.FindDropped(root);
            if (found.Count > 0 && options.UnsupportedElements == FcpxUnsupportedElements.Refuse)
            {
                var first = found[0];
                throw new FcpxUnsupportedException(
                    "unsupported-element",
                    $"The element '{Text.Truncate(first.Name)}' at {Text.Truncate(first.FirstPath, 200)} is not read by this adapter ({(found.Any(e => e.Name == "(other names)") ? "at least " : string.Empty)}{found.Count} unsupported element name(s): {Text.Truncate(string.Join(", ", found.Select(e => e.Name)), 200)}). Set UnsupportedElements to Drop to read without them.");
            }

            dropped = found;
            return reader.ToOtio();
        }
        catch (OtioException error)
        {
            throw new FcpxParseException("otio-error", "The document describes a value OpenTimelineIO rejects: " + Text.Truncate(error.Message), error);
        }
        catch (OverflowException error)
        {
            throw new FcpxLimitException("number-out-of-range", "A time value is outside the supported range.", error);
        }
    }
}
