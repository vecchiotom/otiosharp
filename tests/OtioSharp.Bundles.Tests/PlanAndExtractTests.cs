using System.Text;

namespace OtioSharp.Bundles.Tests;

public class PlanAndExtractTests
{
    private static string[] TwoEqualLengthFiles(Sandbox sandbox, int length)
    {
        var first = sandbox.Combine("a.bin");
        var second = sandbox.Combine("b.bin");
        File.WriteAllBytes(first, new byte[length]);
        File.WriteAllBytes(second, new byte[length]);
        return [first, second];
    }

    private static BundleWriteOptions Counting(Sandbox sandbox, List<string> opened, BundleLimits limits) =>
        new() { MediaBaseDirectory = sandbox.Path, AllowAnyLocalFile = true, Limits = limits, BeforeOpen = opened.Add };

    [SkippableFact]
    public void AnOversizeMediaFileIsRefusedBeforeAnyFileIsHashed()
    {
        using var sandbox = new Sandbox();
        var files = TwoEqualLengthFiles(sandbox, 100);
        var opened = new List<string>();
        var timeline = Fixtures.TimelineWith(files.Select(MediaUrls.FileUrl).ToArray());
        var error = Assert.Throws<BundleLimitException>(() => OtioBundle.WriteOtioz(timeline, sandbox.Combine("out.otioz"), Counting(sandbox, opened, BundleLimits.Default with { MaxEntryBytes = 50 })));
        Assert.Equal("MaxEntryBytes", error.Limit);
        Assert.All(files, file => Assert.Single(opened, path => path == file));
    }

    [SkippableFact]
    public void TooManyDistinctSizesAreRefusedBeforeAnyFileIsHashed()
    {
        using var sandbox = new Sandbox();
        var files = new[] { sandbox.Combine("a.bin"), sandbox.Combine("b.bin"), sandbox.Combine("c.bin"), sandbox.Combine("d.bin") };
        for (var index = 0; index < files.Length; index++)
        {
            File.WriteAllBytes(files[index], new byte[10 + index]);
        }

        var opened = new List<string>();
        var timeline = Fixtures.TimelineWith(files.Select(MediaUrls.FileUrl).ToArray());
        var error = Assert.Throws<BundleLimitException>(() => OtioBundle.WriteOtioz(timeline, sandbox.Combine("out.otioz"), Counting(sandbox, opened, BundleLimits.Default with { MaxEntries = 4 })));
        Assert.Equal("MaxEntries", error.Limit);
        Assert.All(files, file => Assert.Single(opened, path => path == file));
    }

    [SkippableFact]
    public void IdenticalFilesStillCollapseWhenTheirSizeIsWithinTheLimits()
    {
        using var sandbox = new Sandbox();
        var files = TwoEqualLengthFiles(sandbox, 100);
        var opened = new List<string>();
        var timeline = Fixtures.TimelineWith(files.Select(MediaUrls.FileUrl).ToArray());
        var result = OtioBundle.WriteOtioz(timeline, sandbox.Combine("out.otioz"), Counting(sandbox, opened, BundleLimits.Default with { MaxEntries = 3, MaxTotalBytes = 100 }));
        Assert.Single(result.MediaEntries);
    }

    [SkippableFact]
    public void AFailureWhileMovingExtractedNamesPutsBackWhatWasMoved()
    {
        using var sandbox = new Sandbox();
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive => ZipFixture.Add(archive, "media/clip.bin", Encoding.ASCII.GetBytes("data"))));
        var destination = sandbox.NewDirectory("dest");
        var racer = Path.Combine(destination, "media");
        var options = new BundleReadOptions
        {
            BeforeMove = name =>
            {
                if (name == "media")
                {
                    File.WriteAllText(racer, "racer");
                }
            },
        };
        Assert.ThrowsAny<IOException>(() => OtioBundle.ExtractOtioz(bundle, destination, options));
        Assert.Equal([racer], Directory.EnumerateFileSystemEntries(destination));
        Assert.Equal("racer", File.ReadAllText(racer));
    }

    [SkippableFact]
    public void ARollbackNeverRemovesWhatAnotherWriterPutInPlaceAndIsReported()
    {
        using var sandbox = new Sandbox();
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive => ZipFixture.Add(archive, "media/clip.bin", Encoding.ASCII.GetBytes("data"))));
        var destination = sandbox.NewDirectory("dest");
        var content = Path.Combine(destination, "content.otio");
        var options = new BundleReadOptions
        {
            BeforeMove = name =>
            {
                if (name == "media")
                {
                    File.WriteAllText(Path.Combine(destination, "media"), "racer");
                    File.Delete(content);
                    File.WriteAllText(content, "someone else's file, longer than the original");
                }
            },
        };
        var error = Assert.Throws<BundleRollbackException>(() => OtioBundle.ExtractOtioz(bundle, destination, options));
        Assert.IsAssignableFrom<IOException>(error.InnerException);
        Assert.Contains(content, error.LeftBehind);
        Assert.Equal("someone else's file, longer than the original", File.ReadAllText(content));
        Assert.Equal("racer", File.ReadAllText(Path.Combine(destination, "media")));
    }
}
