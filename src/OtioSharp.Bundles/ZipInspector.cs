using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace OtioSharp.Bundles;

internal sealed record BundleEntry(ZipArchiveEntry Entry, bool IsDirectory, string FullName, uint Crc)
{
    internal string[] Segments => (IsDirectory ? FullName[..^1] : FullName).Split('/');
}

internal readonly record struct CentralDirectoryScan(uint[] Checksums, uint[] Sizes);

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

        const int Window = 48;
        var tailLength = (int)Math.Min(length, 22 + 65535 + Window);
        var tail = new byte[tailLength];
        stream.Position = length - tailLength;
        stream.ReadExactly(tail);
        var index = -1;
        for (var candidate = tailLength - 4; candidate >= Math.Max(0, tailLength - 22 - 65535); candidate--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(candidate)) == EndOfCentralDirectory)
            {
                index = candidate;
                break;
            }
        }

        if (index < 0)
        {
            throw new BundleFormatException("Not a zip archive: no end of central directory record.");
        }

        if (index + 22 > tailLength || index + 22 + BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(index + 20)) != tailLength)
        {
            throw new BundleFormatException("Not a valid zip archive: the end of central directory record is not at the end of the file.");
        }

        for (var position = Math.Max(0, index - 48); position <= index - 20; position++)
        {
            var strayLocator = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(position)) == Zip64Locator;
            var sentinelPath = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(index + 4)) == 0xFFFF
                || BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(index + 10)) == 0xFFFF
                || BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(index + 12)) == 0xFFFFFFFF
                || BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(index + 16)) == 0xFFFFFFFF;
            if (strayLocator && !(position == index - 20 && sentinelPath))
            {
                throw new BundleFormatException("Not a valid zip archive: a zip64 locator signature appears where zip readers disagree about it.");
            }
        }

        var diskNumber = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(index + 4));
        var directoryDisk = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(index + 6));
        var entriesOnDisk = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(index + 8));
        long entries = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(index + 10));
        long directorySize = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(index + 12));
        long directoryOffset = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(index + 16));
        if (diskNumber != 0 || directoryDisk != 0 || entriesOnDisk != entries)
        {
            throw new BundleFormatException("Not a valid zip archive: multi-disk archives are not supported.");
        }

        if (entries == 0xFFFF || directorySize == 0xFFFFFFFF || directoryOffset == 0xFFFFFFFF)
        {
            ReadZip64(stream, index, length - tailLength, ref entries, ref directorySize, ref directoryOffset, (entries == 0xFFFF, directorySize == 0xFFFFFFFF, directoryOffset == 0xFFFFFFFF));
        }

        if (entries > limits.MaxEntries)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxEntries), $"The archive declares {entries} entries; the limit is {limits.MaxEntries}.");
        }

        if (directorySize > limits.MaxEntries * 2048L + 65536L || directorySize > length)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxEntries), $"The central directory is {directorySize} bytes, too large for the entry limit.");
        }

        if (directoryOffset < 0 || directoryOffset > length || directorySize > length - directoryOffset)
        {
            throw new BundleFormatException("The central directory is inconsistent.");
        }

        stream.Position = 0;
        return new CentralDirectory(directoryOffset, directorySize, entries);
    }

    internal static CentralDirectoryScan Scan(Stream stream, CentralDirectory directory, BundleLimits limits)
    {
        if (directory.Offset < 0 || directory.Size < 0 || directory.Offset + directory.Size > stream.Length)
        {
            throw new BundleFormatException("The central directory is inconsistent.");
        }

        var checksums = new uint[directory.Entries];
        var sizes = new uint[directory.Entries];
        var header = new byte[46];
        var name = new byte[limits.MaxEntryNameBytes];
        long position = 0;
        long totalNameBytes = 0;
        stream.Position = directory.Offset;
        for (var index = 0; index < directory.Entries; index++)
        {
            if (position + 46 > directory.Size)
            {
                throw new BundleFormatException("The central directory is inconsistent.");
            }

            stream.ReadExactly(header);
            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != 0x02014b50)
            {
                throw new BundleFormatException("The central directory is inconsistent.");
            }

            checksums[index] = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(16));
            sizes[index] = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(24));
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(28));
            long rest = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(30)) + (long)BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(32));
            if (nameLength > limits.MaxEntryNameBytes)
            {
                throw new BundleLimitException(nameof(BundleLimits.MaxEntryNameBytes), $"An entry name is {nameLength} bytes; the limit is {limits.MaxEntryNameBytes}.");
            }

            totalNameBytes += nameLength;
            if (totalNameBytes > limits.MaxTotalNameBytes)
            {
                throw new BundleLimitException(nameof(BundleLimits.MaxTotalNameBytes), $"The entry names total more than {limits.MaxTotalNameBytes} bytes.");
            }

            position += 46 + nameLength + rest;
            if (position > directory.Size)
            {
                throw new BundleFormatException("The central directory is inconsistent.");
            }

            stream.ReadExactly(name.AsSpan(0, nameLength));
            var depth = name.AsSpan(0, nameLength).Count((byte)'/') + 1;
            if (nameLength > 0 && name[nameLength - 1] == (byte)'/')
            {
                depth--;
            }

            if (depth > limits.MaxPathDepth)
            {
                throw new BundleLimitException(nameof(BundleLimits.MaxPathDepth), $"An entry name is {depth} levels deep; the limit is {limits.MaxPathDepth}.");
            }

            stream.Seek(rest, SeekOrigin.Current);
        }

        if (position != directory.Size)
        {
            throw new BundleFormatException("The central directory is inconsistent: its records do not fill the declared size.");
        }

        var following = new byte[4];
        if (directory.Offset + directory.Size + 4 > stream.Length)
        {
            throw new BundleFormatException("The central directory is inconsistent: no end record follows it.");
        }

        stream.Position = directory.Offset + directory.Size;
        stream.ReadExactly(following);
        var signature = BinaryPrimitives.ReadUInt32LittleEndian(following);
        if (signature != EndOfCentralDirectory && signature != Zip64EndOfCentralDirectory)
        {
            throw new BundleFormatException("The central directory is inconsistent: other data follows its declared end.");
        }

        stream.Position = 0;
        return new CentralDirectoryScan(checksums, sizes);
    }

    internal static void Verify(CentralDirectoryScan scan, IReadOnlyList<ZipArchiveEntry> entries)
    {
        if (scan.Checksums.Length != entries.Count)
        {
            throw new BundleFormatException("The central directory is inconsistent.");
        }

        for (var index = 0; index < entries.Count; index++)
        {
            if (scan.Sizes[index] != 0xFFFFFFFF && scan.Sizes[index] != entries[index].Length)
            {
                throw new BundleFormatException("The central directory is inconsistent.");
            }
        }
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
        CheckNames(entries, limits);
        var keys = new HashSet<string>(entries.Count, StringComparer.Ordinal);
        var keyList = new List<string>(entries.Count);
        var files = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        var position = 0;
        foreach (var entry in entries)
        {
            var name = entry.FullName;
            var segments = EntryNames.SplitPath(name, true, out var isDirectory, limits.MaxEntryNameBytes);
            CheckLayout(name, segments, isDirectory, options);
            CheckKind(entry, name);
            CheckSizes(entry, name, isDirectory, limits);
            total = AddChecked(total, entry.Length, limits);
            var key = EntryNames.Key(isDirectory ? name[..^1] : name);
            if (!keys.Add(key))
            {
                throw new BundleFormatException($"The archive holds the entry '{EntryNames.Printable(name)}' more than once.");
            }

            keyList.Add(key);
            if (!isDirectory)
            {
                files.Add(key);
            }

            result.Add(new BundleEntry(entry, isDirectory, name, checksums[position++]));
        }

        if (total >= AggregateRatioFloor && total / Math.Max(1, archiveLength) > limits.MaxCompressionRatio)
        {
            throw new BundleLimitException(nameof(BundleLimits.MaxCompressionRatio), $"The archive expands more than {limits.MaxCompressionRatio} to 1 in total.");
        }

        if (files.Count > 0)
        {
            CheckFilesAreNotDirectories(keyList, files);
        }

        return result;
    }

    private static void CheckNames(IReadOnlyList<ZipArchiveEntry> entries, BundleLimits limits)
    {
        long totalNameBytes = 0;
        foreach (var entry in entries)
        {
            var name = entry.FullName;
            var bytes = Encoding.UTF8.GetByteCount(name);
            if (bytes > limits.MaxEntryNameBytes)
            {
                throw new BundleLimitException(nameof(BundleLimits.MaxEntryNameBytes), $"An entry name is {bytes} bytes; the limit is {limits.MaxEntryNameBytes}.");
            }

            totalNameBytes += bytes;
            if (totalNameBytes > limits.MaxTotalNameBytes)
            {
                throw new BundleLimitException(nameof(BundleLimits.MaxTotalNameBytes), $"The entry names total more than {limits.MaxTotalNameBytes} bytes.");
            }

            var depth = name.AsSpan().Count('/') + 1 - (name.EndsWith('/') ? 1 : 0);
            if (depth > limits.MaxPathDepth)
            {
                throw new BundleLimitException(nameof(BundleLimits.MaxPathDepth), $"An entry name is {depth} levels deep; the limit is {limits.MaxPathDepth}.");
            }
        }
    }

    private static void CheckFilesAreNotDirectories(List<string> keys, HashSet<string> files)
    {
        keys.Sort(SeparatorFirst.Instance);
        for (var index = 0; index + 1 < keys.Count; index++)
        {
            var key = keys[index];
            var next = keys[index + 1];
            if (next.Length > key.Length && next[key.Length] == '/' && next.StartsWith(key, StringComparison.Ordinal) && files.Contains(key))
            {
                throw new BundleFormatException("The archive holds an entry that is both a file and a directory.");
            }
        }
    }

    private sealed class SeparatorFirst : IComparer<string>
    {
        internal static readonly SeparatorFirst Instance = new();

        public int Compare(string? x, string? y)
        {
            var left = x!;
            var right = y!;
            var shared = Math.Min(left.Length, right.Length);
            for (var index = 0; index < shared; index++)
            {
                if (left[index] != right[index])
                {
                    return Rank(left[index]).CompareTo(Rank(right[index]));
                }
            }

            return left.Length.CompareTo(right.Length);
        }

        private static int Rank(char character) => character == '/' ? -1 : character;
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

    private static void ReadZip64(Stream stream, int index, long tailStart, ref long entries, ref long directorySize, ref long directoryOffset, (bool Entries, bool Size, bool Offset) sentinel)
    {
        var locator = tailStart + index - 20;
        if (locator < 0)
        {
            throw new BundleFormatException("Not a valid zip archive: the zip64 locator is missing.");
        }

        var header = new byte[20];
        stream.Position = locator;
        stream.ReadExactly(header);
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != Zip64Locator && !sentinel.Size && !sentinel.Offset)
        {
            return;
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != Zip64Locator || BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)) != 0 || BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(16)) > 1)
        {
            throw new BundleFormatException("Not a valid zip archive: the zip64 locator is missing.");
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

        var onDisk = BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(24));
        var total = BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(32));
        var size = BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(40));
        var start = BinaryPrimitives.ReadUInt64LittleEndian(record.AsSpan(48));
        var mismatch = (!sentinel.Entries && total != (ulong)entries)
            || (!sentinel.Size && size != (ulong)directorySize)
            || (!sentinel.Offset && start != (ulong)directoryOffset);
        if (BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(16)) != 0 || BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(20)) != 0 || onDisk != total || mismatch)
        {
            throw new BundleFormatException("Not a valid zip archive: the zip64 record disagrees with the end of central directory record.");
        }

        entries = total > long.MaxValue ? long.MaxValue : (long)total;
        directorySize = size > long.MaxValue ? long.MaxValue : (long)size;
        directoryOffset = start > long.MaxValue ? long.MaxValue : (long)start;
    }
}
