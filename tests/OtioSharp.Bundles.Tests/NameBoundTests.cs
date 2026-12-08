using System.Text;

namespace OtioSharp.Bundles.Tests;

public class NameBoundTests
{
    private static string DeepName(int index, int depth)
    {
        var builder = new StringBuilder("media/").Append(index.ToString("x8"));
        for (var level = 2; level < depth; level++)
        {
            builder.Append("/a");
        }

        return builder.ToString();
    }

    private static string LongName(int index)
    {
        var builder = new StringBuilder("media/").Append(index.ToString("x8"));
        while (builder.Length < 990)
        {
            builder.Append('/').Append('b', Math.Clamp(989 - builder.Length, 0, 100));
        }

        return builder.ToString();
    }

    private static string Archive(Sandbox sandbox, IEnumerable<string> names) =>
        ZipFixture.Save(sandbox, ZipFixture.WithContent(archive =>
        {
            foreach (var name in names)
            {
                archive.CreateEntry(name);
            }
        }));


    [Fact]
    public void DefaultLimitsAreImmutableAndDocumented()
    {
        Assert.Equal(1024, BundleLimits.Default.MaxEntryNameBytes);
        Assert.Equal(64, BundleLimits.Default.MaxPathDepth);
        Assert.Equal(16L * 1024 * 1024, BundleLimits.Default.MaxTotalNameBytes);
        Assert.Throws<ArgumentOutOfRangeException>(() => BundleLimits.Default with { MaxEntryNameBytes = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => BundleLimits.Default with { MaxEntryNameBytes = 65_536 });
        Assert.Throws<ArgumentOutOfRangeException>(() => BundleLimits.Default with { MaxPathDepth = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => BundleLimits.Default with { MaxTotalNameBytes = 0 });
    }

    [Fact]
    public void ANameLongerThanTheLimitIsRefusedByNameBeforeAnyEntryIsRead()
    {
        using var sandbox = new Sandbox();
        var bundle = Archive(sandbox, ["media/" + new string('a', 1100)]);
        var destination = sandbox.NewDirectory("dest");
        var read = Bounded.Run(() => Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(bundle)));
        Assert.Equal("MaxEntryNameBytes", read.Limit);
        var extract = Bounded.Run(() => Assert.Throws<BundleLimitException>(() => OtioBundle.ExtractOtioz(bundle, destination)));
        Assert.Equal("MaxEntryNameBytes", extract.Limit);
        Assert.Empty(Directory.EnumerateFileSystemEntries(destination));
    }

    [Fact]
    public void ANameDeeperThanTheLimitIsRefusedByName()
    {
        using var sandbox = new Sandbox();
        var bundle = Archive(sandbox, [DeepName(1, 500)]);
        var error = Bounded.Run(() => Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(bundle)));
        Assert.Equal("MaxPathDepth", error.Limit);
        Assert.Contains("500", error.Message);
    }

    [Fact]
    public void ANameAtTheDepthLimitIsAccepted()
    {
        using var sandbox = new Sandbox();
        var bundle = Archive(sandbox, [DeepName(1, 64), DeepName(2, 64) + "/"]);
        Assert.IsType<Timeline>(Bounded.Run(() => OtioBundle.ReadOtioz(bundle, new BundleReadOptions { AllowUnexpectedEntries = true })));
        var tooDeep = Archive(sandbox, [DeepName(1, 65) + "/"]);
        Assert.Equal("MaxPathDepth", Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(tooDeep)).Limit);
    }

    [Fact]
    public void TheSumOfAllNameLengthsIsBounded()
    {
        using var sandbox = new Sandbox();
        var names = Enumerable.Range(0, 200).Select(index => DeepName(index, 8)).ToList();
        var bundle = Archive(sandbox, names);
        var total = names.Sum(name => name.Length) + "content.otio".Length + "version.txt".Length;
        var tight = new BundleReadOptions { AllowUnexpectedEntries = true, Limits = BundleLimits.Default with { MaxTotalNameBytes = total - 1 } };
        Assert.Equal("MaxTotalNameBytes", Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(bundle, tight)).Limit);
        var exact = new BundleReadOptions { AllowUnexpectedEntries = true, Limits = BundleLimits.Default with { MaxTotalNameBytes = total } };
        Assert.IsType<Timeline>(OtioBundle.ReadOtioz(bundle, exact));
    }

    [Fact]
    public void TheDefaultSumOfNameLengthsRefusesManyLongNames()
    {
        using var sandbox = new Sandbox();
        var bundle = Archive(sandbox, Enumerable.Range(0, 17_000).Select(LongName));
        var error = Bounded.Run(() => Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(bundle, new BundleReadOptions { AllowUnexpectedEntries = true })));
        Assert.Equal("MaxTotalNameBytes", error.Limit);
    }

    [Fact]
    public void ManyDeepNamesWithNoSharedPrefixUseMemoryLinearInTheirLength()
    {
        using var sandbox = new Sandbox();
        var bundle = Archive(sandbox, Enumerable.Range(0, 30_000).Select(index => DeepName(index, 60)));
        GC.Collect();
        var allocated = Bounded.Run(() =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            OtioBundle.ReadOtioz(bundle, new BundleReadOptions { AllowUnexpectedEntries = true });
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        Assert.True(allocated < 300L * 1024 * 1024, $"reading allocated {allocated} bytes");
    }

    [Fact]
    public void ManyLongNamesUpToTheDefaultSumUseBoundedMemory()
    {
        using var sandbox = new Sandbox();
        var bundle = Archive(sandbox, Enumerable.Range(0, 16_000).Select(LongName));
        GC.Collect();
        var allocated = Bounded.Run(() =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            OtioBundle.ReadOtioz(bundle, new BundleReadOptions { AllowUnexpectedEntries = true });
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        Assert.True(allocated < 280L * 1024 * 1024, $"reading allocated {allocated} bytes");
    }

    [Fact]
    public void AFileAndALaterEntryBelowItAreStillRefusedInAnyOrder()
    {
        using var sandbox = new Sandbox();
        foreach (var names in new[] { new[] { "media/a", "media/a/b" }, ["media/a/b", "media/a"], ["media/a/b/c", "media/a-x", "media/a"] })
        {
            var bundle = Archive(sandbox, names);
            Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(bundle));
        }

        var siblings = Archive(sandbox, ["media/a", "media/a-b", "media/a0", "media/b/a"]);
        Assert.IsType<Timeline>(OtioBundle.ReadOtioz(siblings));
    }
}
