// Derived from the OpenTimelineIO otioz and otiod adapters, Copyright Contributors to the OpenTimelineIO project, Apache-2.0.
using System.IO.Compression;
using System.Text;

namespace OtioSharp.Bundles;

/// <summary>Reads and writes OpenTimelineIO file bundles: .otioz (a zip archive) and .otiod (a directory). Both hold <c>content.otio</c>, <c>version.txt</c> (OTIOZ) and the local media in a flat <c>media</c> directory.</summary>
public static class OtioBundle
{
    /// <summary>The name of the timeline file in a bundle.</summary>
    public const string ContentFileName = "content.otio";

    /// <summary>The name of the version file in an OTIOZ bundle.</summary>
    public const string VersionFileName = "version.txt";

    /// <summary>The name of the media directory in a bundle.</summary>
    public const string MediaDirectoryName = "media";

    /// <summary>The bundle version written to <see cref="VersionFileName"/>.</summary>
    public const string Version = "1.0.0";

    private static readonly DateTimeOffset EntryTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private const int RegularFileAttributes = unchecked((int)0x81A40000);

    /// <summary>Writes the timeline and its local media to an .otioz zip archive. The media references of the written copy point into <c>media/</c>; the input is not changed. The archive is built beside the destination and moved into place, so a failed write normally leaves nothing behind; the removal of the temporary file is best effort. When <see cref="BundleWriteOptions.Overwrite"/> replaces an existing regular file on Linux or macOS, the new file gets the existing file's permission bits (not setuid, setgid or sticky) from the moment it is created; owner, group, extended attributes and ACLs are not carried over, and a destination that is a symbolic link is refused, never followed. On Windows the replacement takes the inherited permissions of the directory.</summary>
    public static BundleWriteResult WriteOtioz(OtioObject timeline, string path, BundleWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(path);
        options ??= BundleWriteOptions.Default;
        var destination = Path.GetFullPath(path);
        CheckDestination(destination, options.Overwrite, false);
        var plan = MediaPlanner.Plan(timeline, options);
        var result = Describe(plan, options.DryRun ? null : destination);
        if (options.DryRun)
        {
            return result;
        }

        var content = ContentBytes(plan, options.Limits);
        var temporary = TemporaryName(destination);
        try
        {
            var mode = ExistingMode(destination, options.Overwrite);
            WriteZip(temporary, content, plan, mode);
            options.AfterTemporaryWritten?.Invoke(temporary);
            MoveIntoPlace(temporary, destination, options.Overwrite);
        }
        catch
        {
            TryDeleteFile(temporary);
            throw;
        }

        return result;
    }

    /// <summary>Writes the timeline and its local media to an .otiod directory. The directory must not exist; it is built beside the destination and moved into place; on failure the removal of the temporary directory is best effort.</summary>
    public static BundleWriteResult WriteOtiod(OtioObject timeline, string path, BundleWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(path);
        options ??= BundleWriteOptions.Default;
        var destination = Path.GetFullPath(path);
        CheckDestination(destination, false, true);
        var plan = MediaPlanner.Plan(timeline, options);
        var result = Describe(plan, options.DryRun ? null : destination);
        if (options.DryRun)
        {
            return result;
        }

        var content = ContentBytes(plan, options.Limits);
        var temporary = TemporaryName(destination);
        try
        {
            Directory.CreateDirectory(temporary);
            using (var file = new FileStream(Path.Combine(temporary, ContentFileName), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(content);
            }

            Directory.CreateDirectory(Path.Combine(temporary, MediaDirectoryName));
            foreach (var media in plan.Media)
            {
                using var output = new FileStream(Path.Combine(temporary, MediaDirectoryName, media.EntryName[(MediaDirectoryName.Length + 1)..]), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                CopyChecked(media, output);
            }

            if (LinkCheck.ExistsOrIsLink(destination))
            {
                throw new BundleDestinationException($"'{EntryNames.Printable(destination)}' exists, will not overwrite.");
            }

            Directory.Move(temporary, destination);
        }
        catch
        {
            TryDeleteDirectory(temporary);
            throw;
        }

        return result;
    }

    /// <summary>Reads the timeline of an .otioz archive. Only content.otio is decompressed; the archive is checked against the limits and every entry name is validated first.</summary>
    public static OtioObject ReadOtioz(string path, BundleReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        return ReadZip(path, null, options ?? BundleReadOptions.Default);
    }

    /// <summary>Reads the timeline of an .otioz archive and extracts its contents into an existing directory (upstream <c>extract_to_directory</c>). Nothing is overwritten: if the media directory or any extracted name already exists, the call throws before writing.</summary>
    public static OtioObject ExtractOtioz(string path, string directory, BundleReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(directory);
        return ReadZip(path, Path.GetFullPath(directory), options ?? BundleReadOptions.Default);
    }

    /// <summary>Reads the timeline of an .otiod directory. With <see cref="BundleReadOptions.AbsoluteMediaReferencePaths"/> the media references become absolute file URLs inside the directory; a reference that is not a safe relative path throws <see cref="BundleUnsafePathException"/>.</summary>
    public static OtioObject ReadOtiod(string directory, BundleReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(directory);
        options ??= BundleReadOptions.Default;
        var root = Path.GetFullPath(directory);
        if (!Directory.Exists(root))
        {
            throw new BundleFormatException($"'{EntryNames.Printable(root)}' is not a directory.");
        }

        var content = Path.Combine(root, ContentFileName);
        OtioObject result;
        using (var stream = NoFollowFile.OpenRead(content, null, null, null, out _)
            ?? throw new BundleFormatException($"The directory has no {ContentFileName}."))
        {
            result = OtioObject.ReadStream(stream, options.ContentOptions);
        }

        if (options.AbsoluteMediaReferencePaths)
        {
            MakeAbsolute(result, root);
        }

        return result;
    }

    private static void MakeAbsolute(OtioObject root, string directory)
    {
        if (root is not (Timeline or Composition or SerializableCollection or Clip))
        {
            return;
        }

        foreach (var clip in MediaPlanner.ClipsOf(root))
        {
            var map = clip.MediaReferences;
            foreach (var key in map.Keys.ToList())
            {
                if (map[key] is not ExternalReference external)
                {
                    continue;
                }

                var segments = MediaUrls.RelativeSegments(external.TargetUrl);
                LinkCheck.ThrowIfLinkBelow(directory, segments, external.TargetUrl);
                external.TargetUrl = MediaUrls.FileUrl(Path.Combine(directory, Path.Combine(segments)));
            }
        }
    }

    private static OtioObject ReadZip(string path, string? extractTo, BundleReadOptions options)
    {
        if (extractTo is not null && !Directory.Exists(extractTo))
        {
            throw new BundleDestinationException($"Directory '{EntryNames.Printable(extractTo)}' does not exist, cannot unpack otioz there.");
        }

        using var stream = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            var directory = ZipInspector.CheckCentralDirectory(stream, options.Limits);
            var scan = ZipInspector.Scan(stream, directory, options.Limits);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            ZipInspector.Verify(scan, archive.Entries);
            var entries = ZipInspector.Inspect(archive, options, scan.Checksums, stream.Length);
            var content = entries.FirstOrDefault(entry => !entry.IsDirectory && entry.Segments is [ContentFileName])
                ?? throw new BundleFormatException($"The archive has no {ContentFileName}.");
            CheckVersion(entries.FirstOrDefault(entry => !entry.IsDirectory && entry.Segments is [VersionFileName]));
            var result = ReadContent(content, options.ContentOptions);

            if (extractTo is not null)
            {
                Extract(entries, extractTo, stream.Length, options);
            }

            return result;
        }
        catch (InvalidDataException error)
        {
            throw new BundleFormatException("Not a zipfile: " + error.Message, error);
        }
    }

    private static OtioObject ReadContent(BundleEntry content, OtioReadOptions options)
    {
        using var raw = content.Entry.Open();
        using var bounded = new BoundedStream(raw, content.Entry.Length, ContentFileName, content.Crc);
        if (content.Entry.Length > options.MaxBytes)
        {
            return OtioObject.ReadStream(bounded, options);
        }

        using var buffer = new MemoryStream();
        bounded.CopyTo(buffer);
        bounded.EnsureComplete();
        buffer.Position = 0;
        return OtioObject.ReadStream(buffer, options);
    }

    private static void CheckVersion(BundleEntry? version)
    {
        if (version is null)
        {
            return;
        }

        if (version.Entry.Length > 64)
        {
            throw new BundleFormatException($"{VersionFileName} is too large.");
        }

        string text;
        using (var raw = version.Entry.Open())
        using (var bounded = new BoundedStream(raw, version.Entry.Length, VersionFileName, version.Crc))
        using (var reader = new StreamReader(bounded, new UTF8Encoding(false, true)))
        {
            try
            {
                text = reader.ReadToEnd().Trim();
            }
            catch (DecoderFallbackException error)
            {
                throw new BundleFormatException($"{VersionFileName} is not valid UTF-8.", error);
            }

            bounded.EnsureComplete();
        }

        if (!System.Version.TryParse(text, out var parsed) || parsed.Major != 1)
        {
            throw new BundleFormatException($"The bundle version '{EntryNames.Printable(text)}' is not supported; this adapter reads version {Version}.");
        }
    }

    private static void Extract(List<BundleEntry> entries, string destination, long archiveLength, BundleReadOptions options)
    {
        var limits = options.Limits;
        foreach (var name in entries.Select(entry => entry.Segments[0]).Distinct(StringComparer.Ordinal))
        {
            if (LinkCheck.ExistsOrIsLink(Path.Combine(destination, name)))
            {
                throw new BundleDestinationException($"Error: '{EntryNames.Printable(Path.Combine(destination, name))}' already exists on disk, cannot overwrite while unpacking OTIOZ file.");
            }
        }

        var temporary = Path.Combine(destination, ".otioz-extract-" + Guid.NewGuid().ToString("N") + ".tmp");
        var guard = Path.GetFullPath(temporary) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(temporary);
        long written = 0;
        try
        {
            foreach (var entry in entries)
            {
                var target = Path.GetFullPath(Path.Combine(temporary, Path.Combine(entry.Segments)));
                if (!target.StartsWith(guard, StringComparison.Ordinal))
                {
                    throw new BundleUnsafePathException($"Unsafe bundle path '{EntryNames.Printable(entry.FullName)}': it leaves the extraction directory.");
                }

                if (entry.IsDirectory)
                {
                    Directory.CreateDirectory(target);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var raw = entry.Entry.Open();
                using var bounded = new BoundedStream(raw, entry.Entry.Length, entry.FullName, entry.Crc);
                using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                bounded.CopyTo(output);
                bounded.EnsureComplete();
                written += bounded.Count;
                ZipInspector.CheckRunningRatio(written, archiveLength, limits);
            }

            MoveIntoDestination(entries, temporary, destination, options);
            Directory.Delete(temporary);
        }
        catch
        {
            TryDeleteDirectory(temporary);
            throw;
        }
    }

    internal static UnixFileMode? ExistingMode(string destination, bool overwrite)
    {
        const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        const UnixFileMode Kept = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        if (!overwrite || OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using var existing = NoFollowFile.OpenRead(destination, null, null, null, out _);
            return existing is null ? (File.Exists(destination) ? Private : null) : File.GetUnixFileMode(existing.SafeFileHandle) & Kept;
        }
        catch (Exception error) when (error is BundleException or IOException or UnauthorizedAccessException)
        {
            return Private;
        }
    }

    private sealed record MovedItem(string Source, string Target, bool IsDirectory, DateTime Written, long Length);

    private static MovedItem Describe(string source, string target, bool isDirectory)
    {
        if (isDirectory)
        {
            return new MovedItem(source, target, true, default, Directory.EnumerateFileSystemEntries(target).Count());
        }

        var info = new FileInfo(target);
        return new MovedItem(source, target, false, info.LastWriteTimeUtc, info.Length);
    }

    private static void MoveIntoDestination(List<BundleEntry> entries, string temporary, string destination, BundleReadOptions options)
    {
        var moved = new List<MovedItem>();
        try
        {
            foreach (var name in entries.Select(entry => entry.Segments[0]).Distinct(StringComparer.Ordinal))
            {
                options.BeforeMove?.Invoke(name);
                var source = Path.Combine(temporary, name);
                var target = Path.Combine(destination, name);
                var isDirectory = Directory.Exists(source);
                var snapshot = Describe(source, source, isDirectory);
                if (isDirectory)
                {
                    Directory.Move(source, target);
                }
                else
                {
                    File.Move(source, target, false);
                }

                moved.Add(snapshot with { Target = target });
            }
        }
        catch (Exception error)
        {
            var leftBehind = new List<string>();
            for (var index = moved.Count - 1; index >= 0; index--)
            {
                if (!MoveBack(moved[index]))
                {
                    leftBehind.Add(moved[index].Target);
                }
            }

            if (leftBehind.Count > 0)
            {
                throw new BundleRollbackException($"Extraction failed and {leftBehind.Count} extracted name(s) could not be removed from the destination: {string.Join(", ", leftBehind.Select(EntryNames.Printable))}.", leftBehind, error);
            }

            throw;
        }
    }

    private static bool MoveBack(MovedItem item)
    {
        try
        {
            var current = Describe(item.Target, item.Target, item.IsDirectory);
            if (current.Written != item.Written || current.Length != item.Length)
            {
                return false;
            }

            if (item.IsDirectory)
            {
                Directory.Move(item.Target, item.Source);
            }
            else
            {
                File.Move(item.Target, item.Source, false);
            }

            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void WriteZip(string temporary, byte[] content, MediaPlan plan, UnixFileMode? mode)
    {
        var streamOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (mode is { } createMode && !OperatingSystem.IsWindows())
        {
            streamOptions.UnixCreateMode = createMode;
        }

        using var file = new FileStream(temporary, streamOptions);
        if (mode is { } exactMode && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file.SafeFileHandle, exactMode);
        }

        using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddBytes(archive, VersionFileName, Encoding.ASCII.GetBytes(Version));
            AddBytes(archive, ContentFileName, content);
            foreach (var media in plan.Media)
            {
                var entry = archive.CreateEntry(media.EntryName, CompressionLevel.NoCompression);
                entry.LastWriteTime = EntryTime;
                entry.ExternalAttributes = RegularFileAttributes;
                using var output = entry.Open();
                CopyChecked(media, output);
            }
        }

        file.Flush(true);
    }

    private static void AddBytes(ZipArchive archive, string name, byte[] data)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = EntryTime;
        entry.ExternalAttributes = RegularFileAttributes;
        using var output = entry.Open();
        output.Write(data);
    }

    private static void CopyChecked(PlannedMedia media, Stream output)
    {
        using var source = media.Open()
            ?? throw new NotAFileOnDiskException($"The media file '{EntryNames.Printable(media.SourcePath)}' changed while it was being copied.");
        var buffer = new byte[81920];
        long copied = 0;
        int read;
        while ((read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, media.Length - copied + 1))) > 0)
        {
            copied += read;
            if (copied > media.Length)
            {
                break;
            }

            output.Write(buffer, 0, read);
        }

        if (copied != media.Length)
        {
            throw new NotAFileOnDiskException($"The media file '{EntryNames.Printable(media.SourcePath)}' changed while it was being copied.");
        }
    }

    private static byte[] ContentBytes(MediaPlan plan, BundleLimits limits)
    {
        var content = Encoding.UTF8.GetBytes(plan.Result.ToJson());
        if (content.Length > limits.MaxEntryBytes)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxEntryBytes), $"{ContentFileName} is larger than {limits.MaxEntryBytes} bytes.");
        }

        return content;
    }

    private static BundleWriteResult Describe(MediaPlan plan, string? path) =>
        new(path, plan.TotalBytes, plan.Media.Select(media => media.EntryName).ToList(), plan.Replaced);

    private static void CheckDestination(string destination, bool overwrite, bool directoryBundle)
    {
        var parent = Path.GetDirectoryName(destination);
        if (parent is null || !Directory.Exists(parent))
        {
            throw new BundleDestinationException($"Directory '{EntryNames.Printable(parent)}' does not exist, cannot create '{EntryNames.Printable(destination)}'.");
        }

        if (!LinkCheck.ExistsOrIsLink(destination))
        {
            return;
        }

        if (!directoryBundle && overwrite && File.Exists(destination) && !LinkCheck.IsLink(destination))
        {
            return;
        }

        throw new BundleDestinationException($"'{EntryNames.Printable(destination)}' exists, will not overwrite.");
    }

    private static void MoveIntoPlace(string temporary, string destination, bool overwrite)
    {
        try
        {
            File.Move(temporary, destination, overwrite);
        }
        catch (IOException error) when (!overwrite && LinkCheck.ExistsOrIsLink(destination))
        {
            throw new BundleDestinationException($"'{EntryNames.Printable(destination)}' exists, will not overwrite.", error);
        }
    }

    private static string TemporaryName(string destination) =>
        Path.Combine(Path.GetDirectoryName(destination)!, "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp");

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            Directory.Delete(path, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
