using System.Buffers.Binary;
using System.IO.Compression;

namespace OtioSharp.Bundles;

internal sealed record BundleEntry(ZipArchiveEntry Entry, string[] Segments, bool IsDirectory, string FullName, uint Crc);

internal readonly record struct CentralDirectory(long Offset, long Size, long Entries);

internal static class ZipInspector
{
    private const uint EndOfCentralDirectory = 0x06054b50;
    private const uint Zip64Locator = 0x07064b50;
    private const uint Zip64EndOfCentralDirectory = 0x06064b50;
    private const long RatioFloor = 256;
    private const long AggregateRatioFloor = 1024 * 1024;

    internal static CentralDirectory CheckCentralDirectory(Stream stream, BundleLimits limits)
    {
        var length = stream.Length;
        if (length < 22)
        {
            throw new BundleFormatException("Not a zip archive: the file is too small.");
        }

        var tailLength = (int)Math.Min(length, 22 + 65535);
        var tail = new byte[tailLength];
        stream.Position = length - tailLength;
        stream.ReadExactly(tail);
        var index = -1;
        for (var candidate = tailLength - 22; candidate >= 0; candidate--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(candidate)) == EndOfCentralDirectory
                && candidate + 22 + BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(candidate + 20)) <= tailLength)
            {
                index = candidate;
                break;
            }
        }

        if (index < 0)
        {
            throw new BundleFormatException("Not a zip archive: no end of central directory record.");
        }

        long entries = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(index + 10));
        long directorySize = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(index + 12));
        long directoryOffset = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(index + 16));
        if (entries == 0xFFFF || directorySize == 0xFFFFFFFF || directoryOffset == 0xFFFFFFFF)
        {
            ReadZip64(stream, index, length - tailLength, ref entries, ref directorySize, ref directoryOffset);
        }

        if (entries > limits.MaxEntries)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxEntries), $"The archive declares {entries} entries; the limit is {limits.MaxEntries}.");
        }

        if (directorySize > limits.MaxEntries * 2048L + 65536L || directorySize > length)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxEntries), $"The central directory is {directorySize} bytes, too large for the entry limit.");
        }

        stream.Position = 0;
        return new CentralDirectory(directoryOffset, directorySize, entries);
    }

    internal static uint[] ReadChecksums(Stream stream, CentralDirectory directory, IReadOnlyList<ZipArchiveEntry> entries)
    {
        var checksums = new uint[entries.Count];
        if (directory.Entries != entries.Count || directory.Offset < 0 || directory.Offset + directory.Size > stream.Length)
        {
            throw new BundleFormatException("The central directory is inconsistent.");
        }

        var data = new byte[directory.Size];
        stream.Position = directory.Offset;
        stream.ReadExactly(data);
        var position = 0;
        for (var index = 0; index < entries.Count; index++)
        {
            if (position + 46 > data.Length || BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position)) != 0x02014b50)
            {
                throw new BundleFormatException("The central directory is inconsistent.");
            }

            checksums[index] = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 16));
            var declared = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 24));
            if (declared != 0xFFFFFFFF && declared != entries[index].Length)
            {
                throw new BundleFormatException("The central directory is inconsistent.");
            }

            position += 46 + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position + 28)) + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position + 30)) + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(position + 32));
        }

        stream.Position = 0;
        return checksums;
    }

    internal static void CheckRunningRatio(long written, long archiveLength, BundleLimits limits)
    {
        if (written >= AggregateRatioFloor && written / Math.Max(1, archiveLength) > limits.MaxCompressionRatio)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxCompressionRatio), $"The archive expands more than {limits.MaxCompressionRatio} to 1 in total.");
        }
    }

    internal static List<BundleEntry> Inspect(ZipArchive archive, BundleReadOptions options, uint[] checksums, long archiveLength)
    {
        var limits = options.Limits;
        var entries = archive.Entries;
        if (entries.Count > limits.MaxEntries)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxEntries), $"The archive holds {entries.Count} entries; the limit is {limits.MaxEntries}.");
        }

        var result = new List<BundleEntry>(entries.Count);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var files = new HashSet<string>(StringComparer.Ordinal);
        var directories = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        var position = 0;
        foreach (var entry in entries)
        {
            var name = entry.FullName;
            var segments = EntryNames.SplitPath(name, true, out var isDirectory);
            CheckLayout(name, segments, isDirectory, options);
            CheckKind(entry, name);
            CheckSizes(entry, name, isDirectory, limits);
            total = AddChecked(total, entry.Length, limits);
            var key = EntryNames.Key(string.Join('/', segments));
            if (!keys.Add(key))
            {
                throw new BundleFormatException($"The archive holds the entry '{EntryNames.Printable(name)}' more than once.");
            }

            for (var depth = 1; depth < segments.Length; depth++)
            {
                directories.Add(EntryNames.Key(string.Join('/', segments[..depth])));
            }

            (isDirectory ? directories : files).Add(key);
            result.Add(new BundleEntry(entry, segments, isDirectory, name, checksums[position++]));
        }

        if (total >= AggregateRatioFloor && total / Math.Max(1, archiveLength) > limits.MaxCompressionRatio)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxCompressionRatio), $"The archive expands more than {limits.MaxCompressionRatio} to 1 in total.");
        }

        if (files.Overlaps(directories))
        {
            throw new BundleFormatException("The archive holds an entry that is both a file and a directory.");
        }

        return result;
    }

    private static void CheckLayout(string name, string[] segments, bool isDirectory, BundleReadOptions options)
    {
        if (options.AllowUnexpectedEntries)
        {
            return;
        }

        var top = segments[0];
        var fixedFile = segments.Length == 1 && !isDirectory && top is OtioBundle.ContentFileName or OtioBundle.VersionFileName;
        var media = top == OtioBundle.MediaDirectoryName && (segments.Length > 1 || isDirectory);
        var expected = fixedFile || media;
        if (!expected)
        {
            throw new BundleFormatException($"The archive holds the unexpected entry '{EntryNames.Printable(name)}'.");
        }
    }

    private static void CheckKind(ZipArchiveEntry entry, string name)
    {
        var attributes = (uint)entry.ExternalAttributes;
        var unixType = (attributes >> 16) & 0xF000;
        if (unixType is not (0 or 0x8000 or 0x4000) || (attributes & 0x400) != 0)
        {
            throw new BundleLinkException($"The entry '{EntryNames.Printable(name)}' is a symbolic link or a special file.");
        }
    }

    private static void CheckSizes(ZipArchiveEntry entry, string name, bool isDirectory, BundleLimits limits)
    {
        if (isDirectory && entry.Length != 0)
        {
            throw new BundleFormatException($"The directory entry '{EntryNames.Printable(name)}' has data.");
        }

        if (entry.Length > limits.MaxEntryBytes)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxEntryBytes), $"The entry '{EntryNames.Printable(name)}' is {entry.Length} bytes; the limit is {limits.MaxEntryBytes}.");
        }

        if (entry.Length >= RatioFloor && entry.Length / Math.Max(1, entry.CompressedLength) > limits.MaxCompressionRatio)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxCompressionRatio), $"The entry '{EntryNames.Printable(name)}' compresses more than {limits.MaxCompressionRatio} to 1.");
        }
    }

    private static long AddChecked(long total, long length, BundleLimits limits)
    {
        try
        {
            total = checked(total + length);
        }
        catch (OverflowException error)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxTotalBytes), "The archive is larger than the total size limit.", error);
        }

        return total > limits.MaxTotalBytes
            ? throw new BundleLimitException(nameof(BundleLimits.MaxTotalBytes), $"The archive expands to more than {limits.MaxTotalBytes} bytes.")
            : total;
    }

    private static void ReadZip64(Stream stream, int index, long tailStart, ref long entries, ref long directorySize, ref long directoryOffset)
    {
        var locator = tailStart + index - 20;
        if (locator < 0)
        {
            return;
        }

        var header = new byte[20];
        stream.Position = locator;
        stream.ReadExactly(header);
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != Zip64Locator)
        {
            return;
        }

        var offset = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(8));
        if (stream.Length < 56 || offset > (ulong)(stream.Length - 56))
        {
            throw new BundleFormatException("Not a valid zip archive: the zip64 record is out of range.");
        }

        var record = new byte[56];
        stream.Position = (long)offset;
        stream.ReadExactly(record);
        if (BinaryPrimitives.ReadUInt32LittleEndian(record) != Zip64EndOfCentralDirectory)
        {
            throw new BundleFormatException("Not a valid zip archive: the zip64 record is damaged.");
        }

        var total = BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(32));
        var size = BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(40));
        var start = BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(48));
        entries = total > long.MaxValue ? long.MaxValue : (long)total;
        directorySize = size > long.MaxValue ? long.MaxValue : (long)size;
        directoryOffset = start > long.MaxValue ? long.MaxValue : (long)start;
    }
}
