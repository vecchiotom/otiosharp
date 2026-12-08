using System.Buffers.Binary;
using System.Text;

namespace OtioSharp.Bundles.Tests;

public class CentralDirectoryTests
{
    private static byte[] Record(string name)
    {
        var nameBytes = Encoding.ASCII.GetBytes(name);
        var record = new byte[46 + nameBytes.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(record, 0x02014b50);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(6), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(28), (ushort)nameBytes.Length);
        nameBytes.CopyTo(record, 46);
        return record;
    }

    private static byte[] Directory_(IEnumerable<string> names) => names.SelectMany(Record).ToArray();

    private static byte[] Eocd(ushort disk, ushort entries, uint size, uint offset, ushort comment = 0)
    {
        var record = new byte[22 + comment];
        BinaryPrimitives.WriteUInt32LittleEndian(record, 0x06054b50);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), disk);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(8), entries);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(10), entries);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(12), size);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(16), offset);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(20), comment);
        return record;
    }

    private static byte[] Zip64(long offsetOfRecord, ulong entries, ulong size, ulong offset)
    {
        var record = new byte[56 + 20];
        BinaryPrimitives.WriteUInt32LittleEndian(record, 0x06064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(4), 44);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(24), entries);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(32), entries);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(40), size);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(48), offset);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(56), 0x07064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(64), (ulong)offsetOfRecord);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(72), 1);
        return record;
    }

    private static string DeepName(int levels) => "media/" + string.Join('/', Enumerable.Repeat("a", levels - 1));

    private sealed record Valid(byte[] Prefix, ushort Entries, uint Size, uint Offset);

    private static Valid ValidBundle()
    {
        var bytes = ZipFixture.WithContent();
        var start = bytes.Length - 22;
        return new Valid(bytes[..start], BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(start + 10)), BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(start + 12)), BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(start + 16)));
    }

    private static byte[] Desynced(byte[] hidden, ushort hiddenEntries, bool diskVariant)
    {
        var valid = ValidBundle();
        var zip64Offset = valid.Prefix.Length + hidden.Length;
        var zip64 = Zip64(zip64Offset, valid.Entries, valid.Size, valid.Offset);
        var hiddenOffset = (uint)valid.Prefix.Length;
        var eocd = diskVariant
            ? Eocd(0xFFFF, hiddenEntries, (uint)hidden.Length, hiddenOffset)
            : Eocd(0, hiddenEntries, 0xFFFFFFFF, hiddenOffset);
        return [.. valid.Prefix, .. hidden, .. zip64, .. eocd];
    }

    private static void AssertRefused(byte[] bytes, string message)
    {
        using var sandbox = new Sandbox();
        var path = ZipFixture.Save(sandbox, bytes);
        var error = Bounded.Run(() => Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(path)));
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void TheValidBundleUsedByTheCraftedCasesReadsFine()
    {
        using var sandbox = new Sandbox();
        Assert.IsType<Timeline>(OtioBundle.ReadOtioz(ZipFixture.Save(sandbox, ZipFixture.WithContent())));
    }

    [Theory]
    [InlineData(false, "disagrees")]
    [InlineData(true, "multi-disk")]
    public void AHiddenDeepDirectoryBehindAZip64SentinelIsRefused(bool diskVariant, string message) =>
        AssertRefused(Desynced(Directory_([DeepName(101)]), 1, diskVariant), message);

    [Theory]
    [InlineData(false, "disagrees")]
    [InlineData(true, "multi-disk")]
    public void AHiddenHugeDirectoryIsRefusedWithoutMaterialisingIt(bool diskVariant, string message)
    {
        var hidden = Directory_(Enumerable.Range(0, 60_000).Select(index => "m/" + index.ToString("x6")));
        var bytes = Desynced(hidden, 60_000, diskVariant);
        using var sandbox = new Sandbox();
        var path = ZipFixture.Save(sandbox, bytes);
        var allocated = Bounded.Run(() =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var error = Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(path));
            Assert.Contains(message, error.Message);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        Assert.True(allocated < 4L * 1024 * 1024, $"refusing allocated {allocated} bytes");
    }

    [Fact]
    public void DataAfterTheEndRecordAMisplacedCommentOrADiskNumberIsRefused()
    {
        var valid = ValidBundle();
        AssertRefused([.. valid.Prefix, .. Eocd(0, valid.Entries, valid.Size, valid.Offset), 1, 2, 3], "not at the end");
        AssertRefused([.. valid.Prefix, .. Eocd(0, valid.Entries, valid.Size, valid.Offset, 10)[..27]], "not at the end");
        AssertRefused([.. valid.Prefix, .. Eocd(1, valid.Entries, valid.Size, valid.Offset)], "multi-disk");
    }

    [Fact]
    public void AZip64OffsetBeyondTheFileOrWrappingAroundIsAFormatError()
    {
        var valid = ValidBundle();
        foreach (var offset in new[] { ulong.MaxValue, 1UL << 63, (1UL << 63) + 5, 10_000_000UL })
        {
            var zip64 = Zip64(valid.Prefix.Length, valid.Entries, valid.Size, offset);
            AssertRefused([.. valid.Prefix, .. zip64, .. Eocd(0, valid.Entries, valid.Size, 0xFFFFFFFF)], "inconsistent");
        }
    }

    [Fact]
    public void AZip64RecordThatDisagreesWithTheEndRecordIsRefused()
    {
        var valid = ValidBundle();
        var zip64 = Zip64(valid.Prefix.Length, (ulong)valid.Entries + 1, valid.Size, valid.Offset);
        AssertRefused([.. valid.Prefix, .. zip64, .. Eocd(0, valid.Entries, 0xFFFFFFFF, valid.Offset)], "disagrees");
        AssertRefused([.. valid.Prefix, .. Eocd(0, valid.Entries, 0xFFFFFFFF, valid.Offset)], "zip64 locator is missing");
    }

    [Fact]
    public void HeadersAfterTheDeclaredDirectoryAreRefusedBeforeTheZipLibraryCanReadThem()
    {
        var valid = ValidBundle();
        var extra = Directory_(Enumerable.Range(0, 40_000).Select(index => "e" + index.ToString("x5")));
        var bytes = (byte[])[.. valid.Prefix, .. extra, .. Eocd(0, valid.Entries, valid.Size, valid.Offset)];
        using var sandbox = new Sandbox();
        var path = ZipFixture.Save(sandbox, bytes);
        var allocated = Bounded.Run(() =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var error = Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(path));
            Assert.Contains("other data follows", error.Message);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        Assert.True(allocated < 1024 * 1024, $"refusing allocated {allocated} bytes");
    }

    [Fact]
    public void ADirectoryShorterThanItsDeclaredSizeIsRefused()
    {
        var valid = ValidBundle();
        AssertRefused([.. valid.Prefix, .. Eocd(0, valid.Entries, valid.Size + 1, valid.Offset)], "inconsistent");
    }

    [Fact]
    public void AnArchiveOfExactlyTheEntryCountSentinelStillReads()
    {
        var bytes = ZipFixture.WithContent(archive =>
        {
            for (var index = 0; index < 65_533; index++)
            {
                archive.CreateEntry("media/" + index.ToString("x5"));
            }
        });
        using var sandbox = new Sandbox();
        Assert.IsType<Timeline>(Bounded.Run(() => OtioBundle.ReadOtioz(ZipFixture.Save(sandbox, bytes))));
    }

    private static byte[] ClassicWithExtraRecords(int extra, byte[]? trailerInLastComment = null)
    {
        var valid = ValidBundle();
        var directory = valid.Prefix[(int)valid.Offset..].ToArray();
        var extras = Directory_(Enumerable.Range(0, extra).Select(index => "media/" + index.ToString("x5")));
        var all = (byte[])[.. directory, .. extras];
        var count = valid.Entries + extra;
        if (trailerInLastComment is not null)
        {
            var lastStart = 0;
            for (var next = 0; next < all.Length; next += 46 + BinaryPrimitives.ReadUInt16LittleEndian(all.AsSpan(next + 28)) + BinaryPrimitives.ReadUInt16LittleEndian(all.AsSpan(next + 30)) + BinaryPrimitives.ReadUInt16LittleEndian(all.AsSpan(next + 32)))
            {
                lastStart = next;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(all.AsSpan(lastStart + 32), (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(all.AsSpan(lastStart + 32)) + trailerInLastComment.Length));
            all = [.. all, .. trailerInLastComment];
        }

        return [.. valid.Prefix[..(int)valid.Offset], .. all, .. Eocd(0, (ushort)count, (uint)all.Length, valid.Offset)];
    }

    [Theory]
    [InlineData(20)]
    [InlineData(21)]
    [InlineData(30)]
    [InlineData(40)]
    [InlineData(48)]
    public void AFakeZip64LocatorAnywhereInTheWindowBeforeTheEndRecordIsRefused(int distance)
    {
        var trailer = new byte[48];
        BinaryPrimitives.WriteUInt32LittleEndian(trailer.AsSpan(48 - distance), 0x07064b50);
        AssertRefused(ClassicWithExtraRecords(0, trailer), "locator signature");
    }

    [Fact]
    public void ALocatorSignatureJustOutsideTheWindowIsNotMistakenForOne()
    {
        var trailer = new byte[60];
        BinaryPrimitives.WriteUInt32LittleEndian(trailer.AsSpan(60 - 49), 0x07064b50);
        using var sandbox = new Sandbox();
        Assert.IsType<Timeline>(OtioBundle.ReadOtioz(ZipFixture.Save(sandbox, ClassicWithExtraRecords(0, trailer))));
    }

    [Fact]
    public void AClassicArchiveWithTheCountSentinelAndNoZip64RecordReads()
    {
        using var sandbox = new Sandbox();
        var bytes = ClassicWithExtraRecords(65_533);
        Assert.Equal(0xFFFF, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(bytes.Length - 12)));
        Assert.IsType<Timeline>(Bounded.Run(() => OtioBundle.ReadOtioz(ZipFixture.Save(sandbox, bytes))));
    }

    [Fact]
    public void EntryLimitsCountDirectoryRecordsEvenWhenTheyShareOneLocalHeader()
    {
        using var sandbox = new Sandbox();
        var path = ZipFixture.Save(sandbox, ClassicWithExtraRecords(6));
        var options = new BundleReadOptions { AllowUnexpectedEntries = true, Limits = BundleLimits.Default with { MaxEntries = 5 } };
        Assert.Equal("MaxEntries", Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(path, options)).Limit);
    }

    private static byte[] WithArchiveComment(byte[] archive, int length, byte[]? start = null)
    {
        var comment = new byte[length];
        start?.CopyTo(comment, 0);
        var result = (byte[])[.. archive, .. comment];
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(archive.Length - 2), (ushort)length);
        return result;
    }

    [Theory]
    [InlineData(65_487, 20)]
    [InlineData(65_487, 48)]
    [InlineData(65_488, 20)]
    [InlineData(65_488, 30)]
    [InlineData(65_488, 40)]
    [InlineData(65_488, 48)]
    [InlineData(65_500, 21)]
    [InlineData(65_500, 40)]
    [InlineData(65_500, 48)]
    [InlineData(65_535, 20)]
    [InlineData(65_535, 30)]
    [InlineData(65_535, 40)]
    [InlineData(65_535, 48)]
    public void AFakeLocatorIsRefusedEvenWhenALongCommentPushesTheWindowOutOfTheTailBuffer(int comment, int distance)
    {
        var trailer = new byte[48];
        BinaryPrimitives.WriteUInt32LittleEndian(trailer.AsSpan(48 - distance), 0x07064b50);
        AssertRefused(WithArchiveComment(ClassicWithExtraRecords(0, trailer), comment), "locator signature");
    }

    [Theory]
    [InlineData(65_535, false)]
    [InlineData(65_535, true)]
    [InlineData(100, true)]
    public void ALegitArchiveWithALongCommentReadsEvenIfTheCommentHoldsALocatorSignature(int comment, bool signature)
    {
        var bytes = WithArchiveComment(ClassicWithExtraRecords(0), comment, signature ? [0x50, 0x4B, 0x06, 0x07, 0x50, 0x4B, 0x06, 0x07] : null);
        using var sandbox = new Sandbox();
        Assert.IsType<Timeline>(OtioBundle.ReadOtioz(ZipFixture.Save(sandbox, bytes)));
    }
}
