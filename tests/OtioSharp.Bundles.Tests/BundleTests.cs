using System.IO.Compression;
using System.Text;

namespace OtioSharp.Bundles.Tests;

public class BundleTests
{
    [SkippableFact]
    public void DryRunReportsTheTotalMediaSizeWithoutWriting()
    {
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("out.otioz");
        var result = OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, Fixtures.Options() with { DryRun = true });
        var expected = new FileInfo(Path.Combine(Fixtures.Directory_, Fixtures.Dark)).Length + new FileInfo(Path.Combine(Fixtures.Directory_, Fixtures.Light)).Length;
        Assert.Equal(expected, result.MediaBytes);
        Assert.Null(result.Path);
        Assert.False(File.Exists(target));
    }

    [SkippableFact]
    public void NonFileUrlsAndMissingFilesThrowUnderTheDefaultPolicy()
    {
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("out.otioz");
        Assert.Throws<NotAFileOnDiskException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith("http://example.com/a.mov"), target, Fixtures.Options()));
        Assert.Throws<NotAFileOnDiskException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith("nothing_here.mov"), target, Fixtures.Options()));
        Assert.Throws<NotAFileOnDiskException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith("."), target, Fixtures.Options()));
        Assert.False(File.Exists(target));
    }

    [SkippableFact]
    public void CollidingBasenamesThrowUnlessTheyAreIdenticalOrRenamed()
    {
        using var sandbox = new Sandbox();
        var other = sandbox.NewDirectory("other");
        File.WriteAllBytes(Path.Combine(other, Fixtures.Dark), [1, 2, 3]);
        var timeline = Fixtures.TimelineWith(Fixtures.Dark, MediaUrls.FileUrl(Path.Combine(other, Fixtures.Dark)));
        Assert.Throws<BundleNameCollisionException>(() => OtioBundle.WriteOtioz(timeline, sandbox.Combine("a.otioz"), Fixtures.Options()));
        Assert.Throws<BundleNameCollisionException>(() => OtioBundle.WriteOtioz(timeline, sandbox.Combine("a.otioz"), Fixtures.Options() with { DryRun = true }));
        Assert.False(File.Exists(sandbox.Combine("a.otioz")));

        var renamed = OtioBundle.WriteOtioz(timeline, sandbox.Combine("b.otioz"), Fixtures.Options() with { NameCollisions = NameCollisionPolicy.Rename });
        Assert.Equal(["media/OpenTimelineIO@3xDark.png", "media/OpenTimelineIO@3xDark-2.png"], renamed.MediaEntries);
        var read = OtioBundle.ReadOtioz(sandbox.Combine("b.otioz"));
        Assert.Equal(["media/OpenTimelineIO@3xDark.png", "media/OpenTimelineIO@3xDark-2.png"], Fixtures.TargetUrls(read).Distinct());
    }

    [SkippableFact]
    public void IdenticalFilesAreStoredOnceUnlessDeduplicationIsOff()
    {
        using var sandbox = new Sandbox();
        var copy = sandbox.Combine("copy.png");
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), copy);
        var timeline = Fixtures.TimelineWith(Fixtures.Dark, MediaUrls.FileUrl(copy));
        var once = OtioBundle.WriteOtioz(timeline, sandbox.Combine("a.otioz"), Fixtures.Options());
        Assert.Equal(["media/OpenTimelineIO@3xDark.png"], once.MediaEntries);
        Assert.Equal(new FileInfo(copy).Length, once.MediaBytes);
        Assert.All(Fixtures.TargetUrls(OtioBundle.ReadOtioz(sandbox.Combine("a.otioz"))), url => Assert.Equal("media/OpenTimelineIO@3xDark.png", url));

        var twice = OtioBundle.WriteOtioz(timeline, sandbox.Combine("b.otioz"), Fixtures.Options() with { DeduplicateIdenticalFiles = false, NameCollisions = NameCollisionPolicy.Rename });
        Assert.Equal(["media/OpenTimelineIO@3xDark.png", "media/copy.png"], twice.MediaEntries);
        Assert.Throws<BundleNameCollisionException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(Fixtures.Dark, "identical/" + Fixtures.Dark), sandbox.Combine("c.otioz"), Fixtures.Options() with { DeduplicateIdenticalFiles = false }));
    }

    [SkippableFact]
    public void OtiozRoundTripRewritesReferencesAndKeepsEverythingElse()
    {
        using var sandbox = new Sandbox();
        var timeline = Fixtures.MixedTimeline();
        var before = timeline.ToJson();
        var target = sandbox.Combine("out.otioz");
        var written = OtioBundle.WriteOtioz(timeline, target, Fixtures.Options());
        Assert.Equal(before, timeline.ToJson());
        Assert.Equal(target, written.Path);

        var result = OtioBundle.ReadOtioz(target);
        Assert.All(Fixtures.TargetUrls(result), url => Assert.StartsWith("media/OpenTimelineIO@3x", url, StringComparison.Ordinal));
        Assert.DoesNotContain("\\", string.Concat(Fixtures.TargetUrls(result)), StringComparison.Ordinal);
        var conformed = (Timeline)timeline.Clone();
        foreach (var clip in conformed.FindClips())
        {
            var external = (ExternalReference)clip.MediaReference!;
            external.TargetUrl = "media/" + Path.GetFileName(external.TargetUrl);
        }

        Assert.True(conformed.IsEquivalentTo(result));
    }

    [SkippableFact]
    public void ExtractionWritesContentVersionAndMedia()
    {
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("out.otioz");
        OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, Fixtures.Options());
        var directory = sandbox.NewDirectory("unpacked");
        var result = OtioBundle.ExtractOtioz(target, directory);
        Assert.All(MediaPlanner.ClipsOf(result), clip => Assert.IsType<ExternalReference>(clip.MediaReference));
        Assert.Equal("1.0.0", File.ReadAllText(Path.Combine(directory, "version.txt")));
        Assert.True(File.Exists(Path.Combine(directory, "content.otio")));
        Assert.Equal(File.ReadAllBytes(Path.Combine(Fixtures.Directory_, Fixtures.Dark)), File.ReadAllBytes(Path.Combine(directory, "media", Fixtures.Dark)));
        Assert.Equal(File.ReadAllBytes(Path.Combine(Fixtures.Directory_, Fixtures.Light)), File.ReadAllBytes(Path.Combine(directory, "media", Fixtures.Light)));
        Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(directory), entry => Path.GetFileName(entry).StartsWith('.'));
        Assert.True(OtioBundle.ReadOtioz(target).IsEquivalentTo(result), "the extracted timeline differs from the one read from the archive");
        Assert.True(OtioObject.ReadString(File.ReadAllText(Path.Combine(directory, "content.otio"))).IsEquivalentTo(result), "content.otio on disk differs from the extracted timeline");

        Assert.Throws<BundleDestinationException>(() => OtioBundle.ExtractOtioz(target, directory));
        Assert.Throws<BundleDestinationException>(() => OtioBundle.ExtractOtioz(target, sandbox.Combine("missing")));
    }

    [SkippableFact]
    public void AllMissingWritesNoMediaAndRecordsTheOriginalUrl()
    {
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("out.otioz");
        var written = OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, Fixtures.Options(MediaReferencePolicy.AllMissing));
        Assert.Empty(written.MediaEntries);
        Assert.True(written.ReplacedWithMissing > 0);
        var result = OtioBundle.ExtractOtioz(target, sandbox.NewDirectory("unpacked"));
        foreach (var clip in MediaPlanner.ClipsOf(result))
        {
            var missing = Assert.IsType<MissingReference>(clip.MediaReference);
            Assert.Equal("AllMissing specified as the MediaReferencePolicy", missing.Metadata["missing_reference_because"]);
            Assert.Contains("original_target_url", missing.Metadata.Keys);
        }
    }

    [SkippableFact]
    public void AllMissingRoundTripsThroughAnOtiodAndMatchesTheOtioz()
    {
        using var sandbox = new Sandbox();
        var timeline = Fixtures.MixedTimeline();
        var options = Fixtures.Options(MediaReferencePolicy.AllMissing);
        var directory = sandbox.Combine("out.otiod");
        var written = OtioBundle.WriteOtiod(timeline, directory, options);
        Assert.Empty(written.MediaEntries);
        Assert.True(written.ReplacedWithMissing > 0);
        Assert.Equal(["content.otio"], Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(directory, file)).ToArray());
        var result = OtioBundle.ReadOtiod(directory);
        var clips = MediaPlanner.ClipsOf(result).ToList();
        Assert.Equal(MediaPlanner.ClipsOf(timeline).Count(), clips.Count);
        Assert.All(clips, clip =>
        {
            var missing = Assert.IsType<MissingReference>(clip.MediaReference);
            Assert.Equal("AllMissing specified as the MediaReferencePolicy", missing.Metadata["missing_reference_because"]);
            Assert.Contains("original_target_url", missing.Metadata.Keys);
        });
        OtioBundle.WriteOtioz(timeline, sandbox.Combine("out.otioz"), options);
        Assert.True(OtioBundle.ReadOtioz(sandbox.Combine("out.otioz")).IsEquivalentTo(result));
    }

    [SkippableFact]
    public void MissingReferencesKeepTheNameRangeAndMetadataOfTheReplacedReference()
    {
        using var sandbox = new Sandbox();
        var timeline = Fixtures.TimelineWith("http://example.com/a.mov");
        var range = new TimeRange(new RationalTime(5, 24), new RationalTime(10, 24));
        foreach (var clip in timeline.FindClips())
        {
            var external = (ExternalReference)clip.MediaReference!;
            external.Name = "keep me";
            external.AvailableRange = range;
            external.Metadata["note"] = "kept";
        }

        OtioBundle.WriteOtiod(timeline, sandbox.Combine("out.otiod"), Fixtures.Options(MediaReferencePolicy.MissingIfNotFile));
        var result = OtioBundle.ReadOtiod(sandbox.Combine("out.otiod"));
        foreach (var clip in MediaPlanner.ClipsOf(result))
        {
            var missing = Assert.IsType<MissingReference>(clip.MediaReference);
            Assert.Equal("keep me", missing.Name);
            Assert.Equal(range, missing.AvailableRange);
            Assert.Equal("kept", missing.Metadata["note"]);
            Assert.Equal("target_url is not a file scheme url (start with url:)", missing.Metadata["missing_reference_because"]);
            Assert.Equal("http://example.com/a.mov", missing.Metadata["original_target_url"]);
        }
    }

    [SkippableFact]
    public void EveryNamedMediaReferenceOfAClipIsBundled()
    {
        using var sandbox = new Sandbox();
        var timeline = Fixtures.TimelineWith(Fixtures.Dark);
        var clip = timeline.FindClips()[0];
        clip.MediaReferences["proxy"] = new ExternalReference { TargetUrl = Fixtures.Light };
        OtioBundle.WriteOtiod(timeline, sandbox.Combine("out.otiod"), Fixtures.Options());
        var read = (Timeline)OtioBundle.ReadOtiod(sandbox.Combine("out.otiod"));
        var references = read.FindClips()[0].MediaReferences;
        Assert.Equal("media/OpenTimelineIO@3xLight.png", ((ExternalReference)references["proxy"]).TargetUrl);
        Assert.True(File.Exists(sandbox.Combine("out.otiod", "media", Fixtures.Light)));
    }

    [SkippableFact]
    public void OtiodRoundTripAndAbsolutePaths()
    {
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("out.otiod");
        var timeline = Fixtures.MixedTimeline();
        OtioBundle.WriteOtiod(timeline, target, Fixtures.Options());
        Assert.True(File.Exists(Path.Combine(target, "content.otio")));
        Assert.Equal(File.ReadAllBytes(Path.Combine(Fixtures.Directory_, Fixtures.Dark)), File.ReadAllBytes(Path.Combine(target, "media", Fixtures.Dark)));
        Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(sandbox.Path), entry => Path.GetFileName(entry).StartsWith('.'));

        var relative = OtioBundle.ReadOtiod(target);
        Assert.All(Fixtures.TargetUrls(relative), url => Assert.StartsWith("media/", url, StringComparison.Ordinal));
        var absolute = OtioBundle.ReadOtiod(target, new BundleReadOptions { AbsoluteMediaReferencePaths = true });
        var prefix = MediaUrls.FileUrl(target) + "/media/";
        Assert.All(Fixtures.TargetUrls(absolute), url => Assert.StartsWith(prefix, url, StringComparison.Ordinal));
        Assert.False(relative.IsEquivalentTo(absolute));
        var conformed = (Timeline)timeline.Clone();
        foreach (var clip in conformed.FindClips())
        {
            ((ExternalReference)clip.MediaReference!).TargetUrl = MediaUrls.FileUrl(Path.Combine(target, "media", Path.GetFileName(((ExternalReference)clip.MediaReference!).TargetUrl)));
        }

        Assert.True(conformed.IsEquivalentTo(absolute));
    }

    [SkippableFact]
    public void FileNamesWithUrlSpecialCharactersSurviveTheRoundTrip()
    {
        using var sandbox = new Sandbox();
        var odd = sandbox.Combine("100% #1 shot.png");
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), odd);
        var timeline = Fixtures.TimelineWith(MediaUrls.FileUrl(odd));
        OtioBundle.WriteOtiod(timeline, sandbox.Combine("out.otiod"), Fixtures.Options());
        var absolute = OtioBundle.ReadOtiod(sandbox.Combine("out.otiod"), new BundleReadOptions { AbsoluteMediaReferencePaths = true });
        Assert.True(MediaUrls.TryResolveLocal(Fixtures.TargetUrls(absolute)[0], sandbox.Path, out var resolved, out _));
        Assert.True(File.Exists(resolved));
        Assert.Equal("100% #1 shot.png", Path.GetFileName(resolved));
    }

    [SkippableFact]
    public void DestinationsAreNeverOverwrittenUnlessAskedForOtioz()
    {
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("out.otioz");
        File.WriteAllText(target, "precious");
        Assert.Throws<BundleDestinationException>(() => OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, Fixtures.Options()));
        Assert.Equal("precious", File.ReadAllText(target));
        OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, Fixtures.Options() with { Overwrite = true });
        Assert.NotNull(OtioBundle.ReadOtioz(target));

        var directory = sandbox.NewDirectory("existing.otiod");
        Assert.Throws<BundleDestinationException>(() => OtioBundle.WriteOtiod(Fixtures.MixedTimeline(), directory, Fixtures.Options() with { Overwrite = true }));
        Assert.Throws<BundleDestinationException>(() => OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), directory, Fixtures.Options() with { Overwrite = true }));
        Assert.Throws<BundleDestinationException>(() => OtioBundle.WriteOtiod(Fixtures.MixedTimeline(), sandbox.Combine("no", "parent.otiod"), Fixtures.Options()));
    }

    [SkippableFact]
    public void AFailedWriteLeavesNoPartialFiles()
    {
        using var sandbox = new Sandbox();
        var timeline = Fixtures.TimelineWith(Fixtures.Dark, "http://example.com/a.mov");
        Assert.Throws<NotAFileOnDiskException>(() => OtioBundle.WriteOtioz(timeline, sandbox.Combine("out.otioz"), Fixtures.Options()));
        Assert.Throws<NotAFileOnDiskException>(() => OtioBundle.WriteOtiod(timeline, sandbox.Combine("out.otiod"), Fixtures.Options()));
        Assert.Empty(Directory.EnumerateFileSystemEntries(sandbox.Path));
    }

    [SkippableFact]
    public void EntryCountLimitAppliesToWrites()
    {
        using var sandbox = new Sandbox();
        var limited = Fixtures.Options() with { Limits = BundleLimits.Default with { MaxEntries = 3 } };
        Assert.Equal(100_000, BundleLimits.Default.MaxEntries);
        var error = Assert.Throws<BundleLimitException>(() => OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), sandbox.Combine("a.otioz"), limited));
        Assert.Equal("MaxEntries", error.Limit);
        var small = Fixtures.Options() with { Limits = BundleLimits.Default with { MaxEntryBytes = 100 } };
        Assert.Equal("MaxEntryBytes", Assert.Throws<BundleLimitException>(() => OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), sandbox.Combine("b.otioz"), small)).Limit);
        var total = Fixtures.Options() with { Limits = BundleLimits.Default with { MaxTotalBytes = 15_000 } };
        Assert.Equal("MaxTotalBytes", Assert.Throws<BundleLimitException>(() => OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), sandbox.Combine("c.otioz"), total)).Limit);
        Assert.Empty(Directory.EnumerateFileSystemEntries(sandbox.Path));
    }

    [SkippableFact]
    public void ArchiveStoresMediaUncompressedAndWritesVersionFirst()
    {
        using var sandbox = new Sandbox();
        var target = sandbox.Combine("out.otioz");
        OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), target, Fixtures.Options());
        using var archive = ZipFile.OpenRead(target);
        Assert.Equal(["version.txt", "content.otio", "media/OpenTimelineIO@3xDark.png", "media/OpenTimelineIO@3xLight.png"], archive.Entries.Select(entry => entry.FullName));
        using var reader = new StreamReader(archive.GetEntry("version.txt")!.Open(), Encoding.ASCII);
        Assert.Equal("1.0.0", reader.ReadToEnd());
        Assert.Equal(new FileInfo(Path.Combine(Fixtures.Directory_, Fixtures.Dark)).Length, archive.GetEntry("media/" + Fixtures.Dark)!.CompressedLength);
    }

    [SkippableFact]
    public void ABundleOfAClipOrStackAlsoWorks()
    {
        using var sandbox = new Sandbox();
        var clip = new Clip { Name = "solo", MediaReference = new ExternalReference { TargetUrl = Fixtures.Dark } };
        OtioBundle.WriteOtiod(clip, sandbox.Combine("clip.otiod"), Fixtures.Options());
        var read = Assert.IsType<Clip>(OtioBundle.ReadOtiod(sandbox.Combine("clip.otiod")));
        Assert.Equal("media/OpenTimelineIO@3xDark.png", ((ExternalReference)read.MediaReference!).TargetUrl);
        Assert.Throws<ArgumentException>(() => OtioBundle.WriteOtiod(new Gap(), sandbox.Combine("gap.otiod"), Fixtures.Options()));
    }
}
