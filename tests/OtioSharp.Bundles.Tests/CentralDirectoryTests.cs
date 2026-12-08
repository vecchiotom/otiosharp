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

    private static byte[] Desynced(byte[] hidden, int hiddenEntries, bool diskVariant)
    {
        var benign = Directory_(["content.otio"]);
        var zip64Offset = hidden.Length + benign.Length;
        var zip64 = Zip64(zip64Offset, 1, (ulong)benign.Length, (ulong)hidden.Length);
        var eocd = diskVariant
            ? Eocd(0xFFFF, (ushort)hiddenEntries, (uint)hidden.Length, 0)
            : Eocd(0, (ushort)hiddenEntries, 0xFFFFFFFF, 0);
        return [.. hidden, .. benign, .. zip64, .. eocd];
    }

    private static void AssertRefused(byte[] bytes, BundleLimits? limits = null)
    {
        using var sandbox = new Sandbox();
        var path = ZipFixture.Save(sandbox, bytes);
        var options = new BundleReadOptions { Limits = limits ?? BundleLimits.Default };
        Bounded.Run(() => Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(path, options)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHiddenDeepDirectoryBehindAZip64SentinelIsRefused(bool diskVariant) =>
        AssertRefused(Desynced(Directory_([DeepName(101)]), 1, diskVariant));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHiddenHugeDirectoryIsRefusedWithoutMaterialisingIt(bool diskVariant)
    {
        var hidden = Directory_(Enumerable.Range(0, 60_000).Select(index => "m/" + index.ToString("x6")));
        var bytes = Desynced(hidden, 60_000, diskVariant);
        using var sandbox = new Sandbox();
        var path = ZipFixture.Save(sandbox, bytes);
        var allocated = Bounded.Run(() =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(path));
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        Assert.True(allocated < 4L * 1024 * 1024, $"refusing allocated {allocated} bytes");
    }

    [Fact]
    public void ADataAfterTheEndRecordOrACommentThatDoesNotEndTheFileIsRefused()
    {
        var directory = Directory_(["content.otio"]);
        AssertRefused([.. directory, .. Eocd(0, 1, (uint)directory.Length, 0), 1, 2, 3]);
        AssertRefused([.. directory, .. Eocd(0, 1, (uint)directory.Length, 0, 10)]);
        AssertRefused([.. directory, .. Eocd(1, 1, (uint)directory.Length, 0)]);
    }

    [Fact]
    public void AZip64OffsetBeyondTheFileOrWrappingAroundIsAFormatError()
    {
        var directory = Directory_(["content.otio"]);
        foreach (var offset in new[] { ulong.MaxValue, 1UL << 63, (1UL << 63) + 5, 10_000UL })
        {
            var zip64 = Zip64(directory.Length, 1, 46 + 12, offset);
            AssertRefused([.. directory, .. zip64, .. Eocd(0, 1, (uint)directory.Length, 0xFFFFFFFF)]);
        }
    }

    [Fact]
    public void AZip64RecordThatDisagreesWithTheEndRecordIsRefused()
    {
        var directory = Directory_(["content.otio"]);
        var zip64 = Zip64(directory.Length, 2, (ulong)directory.Length, 0);
        AssertRefused([.. directory, .. zip64, .. Eocd(0, 1, 0xFFFFFFFF, 0)]);
        AssertRefused([.. directory, .. Eocd(0, 1, 0xFFFFFFFF, 0)]);
    }
}
