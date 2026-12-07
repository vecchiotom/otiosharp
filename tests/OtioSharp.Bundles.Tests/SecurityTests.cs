using System.IO.Compression;
using System.Text;

namespace OtioSharp.Bundles.Tests;

public class SecurityTests
{
    public static IEnumerable<object[]> HostileNames() =>
    [
        ["../evil.txt"],
        ["media/../../evil.txt"],
        ["media/../evil.txt"],
        ["/etc/evil.txt"],
        ["/evil.txt"],
        ["C:/evil.txt"],
        ["C:evil.txt"],
        ["media/C:/evil.txt"],
        ["media\\..\\evil.txt"],
        ["media\\evil.txt"],
        ["..\\evil.txt"],
        ["..\\..\\evil.txt"],
        ["media/./evil.txt"],
        ["media//evil.txt"],
        ["media/evil.txt/.."],
        ["media/CON"],
        ["media/con.txt"],
        ["media/NUL.mov"],
        ["media/COM1"],
        ["media/LPT9.png"],
        ["media/evil.txt:stream"],
        ["media/evil. "],
        ["media/evil."],
        ["media/evil "],
        ["media/a*b"],
        ["media/a?b"],
        ["media/a|b"],
        ["media/a\u0001b"],
        ["media/a\nb"],
        ["media/a\u202Eb"],
        ["media/\uFFFD"],
        ["media/" + new string('a', 300)],
        ["media/" + new string('a', 1100)],
    ];

    [Theory]
    [MemberData(nameof(HostileNames))]
    public void HostileEntryNamesAreRefusedOnReadAndExtractionWritesNothing(string name)
    {
        using var sandbox = new Sandbox();
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive => ZipFixture.Add(archive, name, [1, 2, 3])));
        var destination = sandbox.NewDirectory("dest");
        Bounded.Run(() =>
        {
            Assert.Throws<BundleUnsafePathException>(() => OtioBundle.ReadOtioz(bundle, new BundleReadOptions { AllowUnexpectedEntries = true }));
            Assert.Throws<BundleUnsafePathException>(() => OtioBundle.ExtractOtioz(bundle, destination, new BundleReadOptions { AllowUnexpectedEntries = true }));
        });
        Assert.Empty(Directory.EnumerateFileSystemEntries(destination));
        Assert.Equal(["bundle.otioz", "dest"], Directory.EnumerateFileSystemEntries(sandbox.Path).Select(Path.GetFileName).Order());
    }

    [SkippableFact]
    public void ZipSlipCannotEscapeTheDestinationOrItsSiblings()
    {
        using var sandbox = new Sandbox();
        var victim = sandbox.NewDirectory("victim");
        var destination = sandbox.NewDirectory("victim/dest");
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive => ZipFixture.Add(archive, "media/../../evil.txt", Encoding.ASCII.GetBytes("pwned"))));
        Assert.Throws<BundleUnsafePathException>(() => OtioBundle.ExtractOtioz(bundle, destination));
        Assert.Empty(Directory.EnumerateFiles(victim));
        Assert.Empty(Directory.EnumerateFileSystemEntries(destination));
        Assert.False(File.Exists(sandbox.Combine("evil.txt")));
    }

    [SkippableFact]
    public void AValidNestedMediaPathExtractsInsideTheDestination()
    {
        using var sandbox = new Sandbox();
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive => ZipFixture.Add(archive, "media/sub/clip.mov", [9, 9])));
        var destination = sandbox.NewDirectory("dest");
        OtioBundle.ExtractOtioz(bundle, destination);
        Assert.Equal([9, 9], File.ReadAllBytes(Path.Combine(destination, "media", "sub", "clip.mov")));
    }

    [SkippableFact]
    public void ADeflateBombIsRefusedByTheCompressionRatioBeforeAnythingIsInflated()
    {
        using var sandbox = new Sandbox();
        var bomb = new byte[64 * 1024 * 1024];
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive => ZipFixture.Add(archive, "media/bomb.bin", bomb, CompressionLevel.SmallestSize)));
        Assert.True(new FileInfo(bundle).Length < 2 * 1024 * 1024);
        var destination = sandbox.NewDirectory("dest");
        var error = Bounded.Run(() => Assert.Throws<BundleLimitException>(() => OtioBundle.ExtractOtioz(bundle, destination)));
        Assert.Equal("MaxCompressionRatio", error.Limit);
        Assert.Empty(Directory.EnumerateFileSystemEntries(destination));
    }

    [SkippableFact]
    public void LargeEntriesAndTotalsAreRefusedByTheirLimits()
    {
        using var sandbox = new Sandbox();
        var data = new byte[3 * 1024 * 1024];
        new Random(7).NextBytes(data);
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive =>
        {
            ZipFixture.Add(archive, "media/a.bin", data, CompressionLevel.NoCompression);
            ZipFixture.Add(archive, "media/b.bin", data, CompressionLevel.NoCompression);
        }));
        var entry = new BundleReadOptions { Limits = BundleLimits.Default with { MaxEntryBytes = 1024 * 1024 } };
        var total = new BundleReadOptions { Limits = BundleLimits.Default with { MaxTotalBytes = 5 * 1024 * 1024 } };
        Assert.Equal("MaxEntryBytes", Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(bundle, entry)).Limit);
        Assert.Equal("MaxTotalBytes", Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(bundle, total)).Limit);
        Assert.NotNull(OtioBundle.ReadOtioz(bundle));
    }

    [SkippableFact]
    public void AHugeNumberOfEntriesIsRefusedByTheCount()
    {
        using var sandbox = new Sandbox();
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive =>
        {
            for (var index = 0; index < 5000; index++)
            {
                archive.CreateEntry("media/f" + index + ".bin");
            }
        }));
        var options = new BundleReadOptions { Limits = BundleLimits.Default with { MaxEntries = 1000 } };
        var error = Bounded.Run(() => Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(bundle, options)));
        Assert.Equal("MaxEntries", error.Limit);
        Assert.NotNull(OtioBundle.ReadOtioz(bundle));
    }

    [SkippableFact]
    public void AZip64EntryCountBeyondTheLimitIsRefusedWithoutReadingTheDirectory()
    {
        using var sandbox = new Sandbox();
        var bytes = new List<byte>(new byte[64]);
        var zip64Offset = bytes.Count;
        bytes.AddRange(BitConverter.GetBytes(0x06064b50u));
        bytes.AddRange(BitConverter.GetBytes(44UL));
        bytes.AddRange(BitConverter.GetBytes((ushort)45));
        bytes.AddRange(BitConverter.GetBytes((ushort)45));
        bytes.AddRange(BitConverter.GetBytes(0u));
        bytes.AddRange(BitConverter.GetBytes(0u));
        bytes.AddRange(BitConverter.GetBytes(1UL << 40));
        bytes.AddRange(BitConverter.GetBytes(1UL << 40));
        bytes.AddRange(BitConverter.GetBytes(46UL * (1UL << 40)));
        bytes.AddRange(BitConverter.GetBytes(0UL));
        bytes.AddRange(BitConverter.GetBytes(0x07064b50u));
        bytes.AddRange(BitConverter.GetBytes(0u));
        bytes.AddRange(BitConverter.GetBytes((ulong)zip64Offset));
        bytes.AddRange(BitConverter.GetBytes(1u));
        bytes.AddRange(BitConverter.GetBytes(0x06054b50u));
        bytes.AddRange(BitConverter.GetBytes((ushort)0));
        bytes.AddRange(BitConverter.GetBytes((ushort)0));
        bytes.AddRange(BitConverter.GetBytes((ushort)0xFFFF));
        bytes.AddRange(BitConverter.GetBytes((ushort)0xFFFF));
        bytes.AddRange(BitConverter.GetBytes(0xFFFFFFFFu));
        bytes.AddRange(BitConverter.GetBytes(0xFFFFFFFFu));
        bytes.AddRange(BitConverter.GetBytes((ushort)0));
        var path = ZipFixture.Save(sandbox, [.. bytes]);
        var error = Bounded.Run(() => Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(path)));
        Assert.Equal("MaxEntries", error.Limit);
        Assert.Contains("declares", error.Message, StringComparison.Ordinal);
    }

    [SkippableFact]
    public void AnEntryThatInflatesBeyondItsDeclaredSizeIsRefused()
    {
        using var sandbox = new Sandbox();
        var bytes = ZipFixture.WithContent(archive => ZipFixture.Add(archive, "media/liar.bin", new byte[2 * 1024 * 1024]));
        ZipFixture.PatchUncompressedSize(bytes, "media/liar.bin", 10);
        var bundle = ZipFixture.Save(sandbox, bytes);
        var destination = sandbox.NewDirectory("dest");
        Bounded.Run(() => Assert.Throws<BundleFormatException>(() => OtioBundle.ExtractOtioz(bundle, destination)));
        Assert.Empty(Directory.EnumerateFileSystemEntries(destination));
    }

    [SkippableFact]
    public void ContentThatInflatesBeyondItsDeclaredSizeIsRefused()
    {
        using var sandbox = new Sandbox();
        var padded = Encoding.UTF8.GetBytes(new Timeline { Name = new string('x', 5000) }.ToJson());
        var bytes = ZipFixture.WithContent(content: padded);
        ZipFixture.PatchUncompressedSize(bytes, "content.otio", 100);
        Bounded.Run(() => Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(ZipFixture.Save(sandbox, bytes))));
    }

    [SkippableFact]
    public void ContentIsReadWithTheConfiguredOtioReadOptions()
    {
        using var sandbox = new Sandbox();
        var large = Encoding.UTF8.GetBytes(new Timeline { Name = new string('x', 5000) }.ToJson());
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(content: large));
        var small = new BundleReadOptions { ContentOptions = OtioReadOptions.Default with { MaxBytes = 1000 } };
        Assert.Equal(OtioReadOptions.DocumentTooLargeCode, Assert.Throws<OtioException>(() => OtioBundle.ReadOtioz(bundle, small)).Code);

        var nested = ZipFixture.Save(sandbox, ZipFixture.WithContent(content: Encoding.UTF8.GetBytes(new string('[', 400) + new string(']', 400))), "nested.otioz");
        Assert.Equal(OtioReadOptions.NestingTooDeepCode, Assert.Throws<OtioException>(() => OtioBundle.ReadOtioz(nested)).Code);
    }

    [Theory]
    [InlineData(0xA1FF)]
    [InlineData(0x61FF)]
    [InlineData(0x11FF)]
    [InlineData(0xC1FF)]
    [InlineData(0x21FF)]
    public void SymbolicLinksAndSpecialFilesInAnArchiveAreRefused(int unixMode)
    {
        using var sandbox = new Sandbox();
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive =>
        {
            var entry = ZipFixture.Add(archive, "media/link", Encoding.ASCII.GetBytes("/etc/passwd"));
            entry.ExternalAttributes = unchecked((int)((uint)unixMode << 16));
        }));
        var destination = sandbox.NewDirectory("dest");
        Assert.Throws<BundleLinkException>(() => OtioBundle.ExtractOtioz(bundle, destination));
        Assert.Throws<BundleLinkException>(() => OtioBundle.ReadOtioz(bundle));
        Assert.Empty(Directory.EnumerateFileSystemEntries(destination));
    }

    [SkippableFact]
    public void WindowsReparsePointAttributesAreRefused()
    {
        using var sandbox = new Sandbox();
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive => ZipFixture.Add(archive, "media/junction", [1]).ExternalAttributes = 0x400));
        Assert.Throws<BundleLinkException>(() => OtioBundle.ReadOtioz(bundle));
    }

    [SkippableFact]
    public void DuplicateAndCaseOrNormalizationCollidingNamesAreRefused()
    {
        using var sandbox = new Sandbox();
        foreach (var second in new[] { "media/a.mov", "media/A.MOV" })
        {
            var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive =>
            {
                ZipFixture.Add(archive, "media/a.mov", [1]);
                ZipFixture.Add(archive, second, [2]);
            }), "dup.otioz");
            Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(bundle));
            File.Delete(bundle);
        }

        var composed = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive =>
        {
            ZipFixture.Add(archive, "media/caf\u00e9.mov", [1]);
            ZipFixture.Add(archive, "media/cafe\u0301.mov", [2]);
        }), "nfc.otioz");
        Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(composed));

        var twoContents = ZipFixture.Save(sandbox, ZipFixture.Build(archive =>
        {
            ZipFixture.Add(archive, "content.otio", ZipFixture.MinimalContent);
            ZipFixture.Add(archive, "content.otio", ZipFixture.MinimalContent);
        }), "twice.otioz");
        Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(twoContents));
    }

    [SkippableFact]
    public void AFileCannotAlsoBeADirectory()
    {
        using var sandbox = new Sandbox();
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive =>
        {
            ZipFixture.Add(archive, "media/a", [1]);
            ZipFixture.Add(archive, "media/a/b", [2]);
        }));
        Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(bundle));
    }

    [SkippableFact]
    public void UnexpectedEntriesAreRefusedUnlessAllowed()
    {
        using var sandbox = new Sandbox();
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive =>
        {
            ZipFixture.Add(archive, "run.sh", [1]);
            ZipFixture.Add(archive, "notes/readme.txt", [2]);
        }));
        Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(bundle));
        var destination = sandbox.NewDirectory("dest");
        OtioBundle.ExtractOtioz(bundle, destination, new BundleReadOptions { AllowUnexpectedEntries = true });
        Assert.True(File.Exists(Path.Combine(destination, "run.sh")));
        Assert.True(File.Exists(Path.Combine(destination, "notes", "readme.txt")));
    }

    [SkippableFact]
    public void MalformedArchivesRaiseFormatExceptions()
    {
        using var sandbox = new Sandbox();
        var notZip = ZipFixture.Save(sandbox, Encoding.ASCII.GetBytes("this is not a zip file at all, just text"), "text.otioz");
        var empty = ZipFixture.Save(sandbox, [], "empty.otioz");
        var good = ZipFixture.WithContent();
        var truncated = ZipFixture.Save(sandbox, good[..(good.Length - 10)], "truncated.otioz");
        var noContent = ZipFixture.Save(sandbox, ZipFixture.Build(archive => ZipFixture.Add(archive, "version.txt", Encoding.ASCII.GetBytes("1.0.0"))), "nocontent.otioz");
        var wrongVersion = ZipFixture.Save(sandbox, ZipFixture.Build(archive =>
        {
            ZipFixture.Add(archive, "version.txt", Encoding.ASCII.GetBytes("2.0.0"));
            ZipFixture.Add(archive, "content.otio", ZipFixture.MinimalContent);
        }), "version.otioz");
        var junkVersion = ZipFixture.Save(sandbox, ZipFixture.Build(archive =>
        {
            ZipFixture.Add(archive, "version.txt", Encoding.ASCII.GetBytes("banana"));
            ZipFixture.Add(archive, "content.otio", ZipFixture.MinimalContent);
        }), "junk.otioz");
        var contentDirectory = ZipFixture.Save(sandbox, ZipFixture.Build(archive => archive.CreateEntry("content.otio/")), "dir.otioz");
        foreach (var path in new[] { notZip, empty, truncated, noContent, wrongVersion, junkVersion, contentDirectory })
        {
            Bounded.Run(() => Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtioz(path)));
        }

        Assert.Throws<FileNotFoundException>(() => OtioBundle.ReadOtioz(sandbox.Combine("missing.otioz")));
    }

    [SkippableFact]
    public void ExtractionNeverOverwritesOrFollowsExistingEntries()
    {
        using var sandbox = new Sandbox();
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive => ZipFixture.Add(archive, "media/a.mov", [1])));
        var elsewhere = sandbox.NewDirectory("elsewhere");
        var destination = sandbox.NewDirectory("dest");
        Skip.IfNot(TryLink(Path.Combine(destination, "media"), elsewhere), "links cannot be created here");
        Assert.Throws<BundleDestinationException>(() => OtioBundle.ExtractOtioz(bundle, destination));
        Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere));

        var second = sandbox.NewDirectory("second");
        File.WriteAllText(Path.Combine(second, "content.otio"), "mine");
        Assert.Throws<BundleDestinationException>(() => OtioBundle.ExtractOtioz(bundle, second));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(second, "content.otio")));
        Assert.Equal(["content.otio"], Directory.EnumerateFileSystemEntries(second).Select(Path.GetFileName));
    }

    [SkippableFact]
    public void ReadingAnOtiodNeverFollowsALinkedContentFile()
    {
        using var sandbox = new Sandbox();
        var outside = sandbox.Combine("outside.otio");
        File.WriteAllBytes(outside, ZipFixture.MinimalContent);
        var directory = sandbox.NewDirectory("b.otiod");
        Skip.IfNot(TryLinkFile(Path.Combine(directory, "content.otio"), outside), "links cannot be created here");
        Assert.Throws<BundleLinkException>(() => OtioBundle.ReadOtiod(directory));
        Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtiod(sandbox.NewDirectory("empty.otiod")));
        Assert.Throws<BundleFormatException>(() => OtioBundle.ReadOtiod(sandbox.Combine("nope")));
    }

    [Theory]
    [InlineData("../outside.mov")]
    [InlineData("media/../../outside.mov")]
    [InlineData("/etc/passwd")]
    [InlineData("file:///etc/passwd")]
    [InlineData("http://example.com/a.mov")]
    [InlineData("C:/windows/win.ini")]
    [InlineData("media\\..\\outside.mov")]
    [InlineData("media/%2e%2e/outside.mov")]
    [InlineData("media/CON")]
    [InlineData("")]
    public void HostileMediaReferencesAreRefusedWhenMakingPathsAbsolute(string url)
    {
        using var sandbox = new Sandbox();
        var directory = sandbox.NewDirectory("b.otiod");
        var timeline = Fixtures.TimelineWith(url);
        File.WriteAllText(Path.Combine(directory, "content.otio"), timeline.ToJson());
        Assert.NotNull(OtioBundle.ReadOtiod(directory));
        Assert.Throws<BundleUnsafePathException>(() => OtioBundle.ReadOtiod(directory, new BundleReadOptions { AbsoluteMediaReferencePaths = true }));
    }

    [SkippableFact]
    public void AMediaDirectoryThatIsALinkIsRefusedWhenMakingPathsAbsolute()
    {
        using var sandbox = new Sandbox();
        var directory = sandbox.NewDirectory("b.otiod");
        var elsewhere = sandbox.NewDirectory("elsewhere");
        File.WriteAllText(Path.Combine(directory, "content.otio"), Fixtures.TimelineWith("media/a.mov").ToJson());
        Skip.IfNot(TryLink(Path.Combine(directory, "media"), elsewhere), "links cannot be created here");
        Assert.Throws<BundleLinkException>(() => OtioBundle.ReadOtiod(directory, new BundleReadOptions { AbsoluteMediaReferencePaths = true }));
    }

    [SkippableFact]
    public void OtiodContentIsReadWithTheConfiguredOtioReadOptions()
    {
        using var sandbox = new Sandbox();
        var directory = sandbox.NewDirectory("b.otiod");
        File.WriteAllText(Path.Combine(directory, "content.otio"), new Timeline { Name = new string('x', 5000) }.ToJson());
        var small = new BundleReadOptions { ContentOptions = OtioReadOptions.Default with { MaxBytes = 1000 } };
        Assert.Equal(OtioReadOptions.DocumentTooLargeCode, Assert.Throws<OtioException>(() => OtioBundle.ReadOtiod(directory, small)).Code);
    }

    [SkippableFact]
    public void MediaThatIsASymbolicLinkIsNeverCopied()
    {
        using var sandbox = new Sandbox();
        var secret = sandbox.Combine("secret.txt");
        File.WriteAllText(secret, "secret");
        var link = sandbox.Combine("shot.mov");
        Skip.IfNot(TryLinkFile(link, secret), "links cannot be created here");
        var timeline = Fixtures.TimelineWith(MediaUrls.FileUrl(link));
        var policies = new[] { MediaReferencePolicy.ErrorIfNotFile, MediaReferencePolicy.MissingIfNotFile };
        foreach (var policy in policies)
        {
            Assert.Throws<BundleLinkException>(() => OtioBundle.WriteOtioz(timeline, sandbox.Combine("out.otioz"), Fixtures.Options(policy)));
        }

        Assert.False(File.Exists(sandbox.Combine("out.otioz")));
    }

    [SkippableFact]
    public void AFileSwappedForALinkBetweenPlanAndCopyIsRefusedAndNothingIsCopied()
    {
        using var sandbox = new Sandbox();
        var media = sandbox.Combine("shot.png");
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), media);
        var secret = sandbox.Combine("secret.txt");
        File.WriteAllText(secret, "secret");
        var opens = 0;
        var options = Fixtures.Options() with
        {
            BeforeOpen = path =>
            {
                if (++opens == 2 && path == media)
                {
                    File.Delete(media);
                    File.CreateSymbolicLink(media, secret);
                }
            },
        };
        Skip.IfNot(TryLinkFile(sandbox.Combine("probe"), secret), "links cannot be created here");
        Assert.Throws<BundleLinkException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(media)), sandbox.Combine("out.otioz"), options));
        Assert.False(File.Exists(sandbox.Combine("out.otioz")));
        Assert.Equal(2, opens);
    }

    [SkippableFact]
    public void AFileSwappedForAnotherFileBetweenPlanAndCopyIsRefused()
    {
        using var sandbox = new Sandbox();
        var media = sandbox.Combine("shot.png");
        File.WriteAllBytes(media, new byte[1000]);
        var opens = 0;
        var options = Fixtures.Options() with
        {
            BeforeOpen = path =>
            {
                if (++opens == 2 && path == media)
                {
                    File.WriteAllBytes(media + ".new", Enumerable.Repeat((byte)7, 1000).ToArray());
                    File.Move(media + ".new", media, true);
                }
            },
        };
        Assert.Throws<NotAFileOnDiskException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(media)), sandbox.Combine("out.otioz"), options));
        Assert.False(File.Exists(sandbox.Combine("out.otioz")));
    }

    [SkippableFact]
    public void ANamedPipeIsRefusedWithoutBlocking()
    {
        Skip.If(OperatingSystem.IsWindows(), "not applicable on Windows");
        using var sandbox = new Sandbox();
        var pipe = sandbox.Combine("pipe.mov");
        var export = System.Runtime.InteropServices.NativeLibrary.GetExport(System.Runtime.InteropServices.NativeLibrary.GetMainProgramHandle(), "mkfifo");
        var made = System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer<MakeFifoFunction>(export)(pipe, 0x1A4);
        Assert.Equal(0, made);
        Bounded.Run(() => Assert.Throws<NotAFileOnDiskException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(pipe)), sandbox.Combine("out.otioz"), Fixtures.Options())));
        var written = Bounded.Run(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(pipe)), sandbox.Combine("missing.otioz"), Fixtures.Options(MediaReferencePolicy.MissingIfNotFile)));
        Assert.Empty(written.MediaEntries);
    }

    [SkippableFact]
    public void AParentDirectoryReplacedByALinkBetweenPlanAndCopyEscapesNothing()
    {
        using var sandbox = new Sandbox();
        var root = sandbox.NewDirectory("root");
        var inner = Path.Combine(root, "sub");
        Directory.CreateDirectory(inner);
        var media = Path.Combine(inner, Fixtures.Dark);
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), media);
        var outside = sandbox.NewDirectory("outside");
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), Path.Combine(outside, Fixtures.Dark));
        var swapped = false;
        var options = Fixtures.Options() with
        {
            MediaRoots = [root],
            BeforeOpen = path =>
            {
                if (path == media && !swapped && File.Exists(media) && ++Counter.Value == 2)
                {
                    Directory.Move(inner, inner + ".old");
                    swapped = TryLink(inner, outside);
                }
            },
        };
        Counter.Value = 0;
        Skip.IfNot(TryLink(sandbox.Combine("probe"), outside), "links cannot be created here");
        Assert.Throws<BundleMediaOutsideRootException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(media)), sandbox.Combine("out.otioz"), options));
        Assert.False(File.Exists(sandbox.Combine("out.otioz")));
    }

    [SkippableFact]
    public void ManyEntriesJustUnderOneMebibyteThatCompressHeavilyAreRefused()
    {
        using var sandbox = new Sandbox();
        var chunk = new byte[1000 * 1024];
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive =>
        {
            for (var index = 0; index < 300; index++)
            {
                ZipFixture.Add(archive, "media/f" + index + ".bin", chunk, CompressionLevel.SmallestSize);
            }
        }));
        var error = Bounded.Run(() => Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(bundle)));
        Assert.Equal("MaxCompressionRatio", error.Limit);
    }

    [SkippableFact]
    public void WritingWithoutMediaRootsNeedsAnExplicitOptIn()
    {
        using var sandbox = new Sandbox();
        var strict = Fixtures.Options() with { AllowAnyLocalFile = false };
        Assert.Throws<BundleMediaOutsideRootException>(() => OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), sandbox.Combine("a.otioz"), strict));
        Assert.False(File.Exists(sandbox.Combine("a.otioz")));
        OtioBundle.WriteOtioz(Fixtures.MixedTimeline(), sandbox.Combine("b.otioz"), strict with { MediaRoots = [Fixtures.Directory_] });
    }

    [Theory]
    [InlineData("COM1")]
    [InlineData("com\u00B9.txt")]
    [InlineData("LPT\u00B3")]
    [InlineData("NUL.mov")]
    public void ReservedDeviceNamesIncludingSuperscriptDigitsAreRecognized(string name)
    {
        Assert.True(EntryNames.IsReservedDeviceName(name));
        Assert.Throws<BundleUnsafePathException>(() => EntryNames.ValidateFileName(name));
    }

    [SkippableFact]
    public void TheWindowsFileInformationLayoutMatchesTheDocumentedStructure()
    {
        var type = typeof(NoFollowFile.ByHandleFileInformation);
        Assert.Equal(52, System.Runtime.InteropServices.Marshal.SizeOf(type));
        var expected = new Dictionary<string, int>
        {
            ["FileAttributes"] = 0,
            ["CreationTimeLow"] = 4,
            ["LastAccessTimeLow"] = 12,
            ["LastWriteTimeLow"] = 20,
            ["VolumeSerialNumber"] = 28,
            ["FileSizeHigh"] = 32,
            ["FileSizeLow"] = 36,
            ["NumberOfLinks"] = 40,
            ["FileIndexHigh"] = 44,
            ["FileIndexLow"] = 48,
        };
        foreach (var (field, offset) in expected)
        {
            Assert.Equal(offset, (int)System.Runtime.InteropServices.Marshal.OffsetOf(type, field));
        }
    }

    [SkippableFact]
    public void AFileReplacedByAnotherFileHasAnotherIdentity()
    {
        using var sandbox = new Sandbox();
        var path = sandbox.Combine("a.bin");
        File.WriteAllBytes(path, [1]);
        File.WriteAllBytes(path + ".b", [2]);
        using var first = NoFollowFile.OpenRead(path, null, null, null, out var before);
        Assert.NotNull(first);
        Assert.NotNull(before);
        Assert.NotEqual(0, before!.Value.Index);
        first!.Dispose();
        File.Move(path + ".b", path, true);
        using var second = NoFollowFile.OpenRead(path, null, null, null, out var after);
        Assert.NotNull(after);
        Assert.NotEqual(before, after);
    }

    [SkippableFact]
    public void ManyCentralDirectoryEntriesSharingOneEntryAreRefusedByTheWholeArchiveRatio()
    {
        using var sandbox = new Sandbox();
        var block = new byte[4096];
        new Random(3).NextBytes(block);
        var data = Enumerable.Range(0, 60 * 1024).Select(index => block[index % 4096]).ToArray();
        var original = ZipFixture.WithContent(archive => ZipFixture.Add(archive, "media/a0000", data));
        var endOffset = original.Length - 22;
        var directoryOffset = BitConverter.ToInt32(original, endOffset + 16);
        var directory = original[directoryOffset..endOffset];
        var records = new List<byte[]>();
        for (var position = 0; position < directory.Length;)
        {
            var length = 46 + BitConverter.ToUInt16(directory, position + 28) + BitConverter.ToUInt16(directory, position + 30) + BitConverter.ToUInt16(directory, position + 32);
            records.Add(directory[position..(position + length)]);
            position += length;
        }

        var media = records.Single(record => Encoding.ASCII.GetString(record, 46, BitConverter.ToUInt16(record, 28)) == "media/a0000");
        Assert.True(data.Length / (long)BitConverter.ToInt32(media, 20) is > 10 and < 100);
        var extra = new List<byte[]>();
        for (var index = 1; index <= 60; index++)
        {
            var clone = (byte[])media.Clone();
            Encoding.ASCII.GetBytes("media/a" + index.ToString("D4")).CopyTo(clone, 46);
            extra.Add(clone);
        }

        var all = records.Concat(extra).ToList();
        var newDirectory = all.SelectMany(record => record).ToArray();
        var end = original[endOffset..].ToArray();
        BitConverter.GetBytes((ushort)all.Count).CopyTo(end, 8);
        BitConverter.GetBytes((ushort)all.Count).CopyTo(end, 10);
        BitConverter.GetBytes(newDirectory.Length).CopyTo(end, 12);
        var forged = original[..directoryOffset].Concat(newDirectory).Concat(end).ToArray();
        var path = ZipFixture.Save(sandbox, forged);
        var error = Bounded.Run(() => Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(path)));
        Assert.Equal("MaxCompressionRatio", error.Limit);
        Assert.Contains("in total", error.Message, StringComparison.Ordinal);
    }

    [SkippableFact]
    public void ARootThatIsALinkIsResolvedOnceAndRetargetingItRefusesTheMedia()
    {
        using var sandbox = new Sandbox();
        var first = sandbox.NewDirectory("first");
        var second = sandbox.NewDirectory("second");
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), Path.Combine(first, Fixtures.Dark));
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), Path.Combine(second, Fixtures.Dark));
        var root = sandbox.Combine("root");
        Skip.IfNot(TryLink(root, first), "links cannot be created here");
        var media = Path.Combine(root, Fixtures.Dark);
        var opens = 0;
        var options = Fixtures.Options() with
        {
            MediaRoots = [root],
            BeforeOpen = path =>
            {
                if (++opens == 2)
                {
                    Directory.Delete(root);
                    Directory.CreateSymbolicLink(root, second);
                }
            },
        };
        Assert.Throws<BundleMediaOutsideRootException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(media)), sandbox.Combine("out.otioz"), options));
        Assert.False(File.Exists(sandbox.Combine("out.otioz")));
    }

    private static class Counter
    {
        [ThreadStatic]
        internal static int Value;
    }

    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.Cdecl)]
    private delegate int MakeFifoFunction([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string path, int mode);

    [SkippableFact]
    public void HardLinkedAndRegularMediaAreAccepted()
    {
        using var sandbox = new Sandbox();
        var original = sandbox.Combine("original.png");
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), original);
        var hard = sandbox.Combine("hard.png");
        Skip.IfNot(TryHardLink(hard, original), "links cannot be created here");
        var result = OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(hard)), sandbox.Combine("out.otioz"), Fixtures.Options());
        Assert.Equal(["media/hard.png"], result.MediaEntries);
    }

    [SkippableFact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void AMissingFileIsNullAndAnUnsearchableDirectoryIsReportedWithItsOwnErrno()
    {
        Skip.If(OperatingSystem.IsWindows(), "Unix only");
        using var sandbox = new Sandbox();
        Assert.Null(NoFollowFile.OpenRead(sandbox.Combine("absent.png"), null, null, null, out _));
        var locked = sandbox.NewDirectory("locked");
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), Path.Combine(locked, "a.png"));
        var original = File.GetUnixFileMode(locked);
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            Skip.If(Directory.Exists(locked) && File.Exists(Path.Combine(locked, "a.png")), "permissions are not enforced for this user");
            var error = Assert.Throws<IOException>(() => NoFollowFile.OpenRead(Path.Combine(locked, "a.png"), null, null, null, out _));
            Assert.Contains("errno 13", error.Message);
        }
        finally
        {
            File.SetUnixFileMode(locked, original);
        }
    }

    [SkippableFact]
    public void AWindowsRootBelowAJunctionOrBehindALinkChainOrAShortNameIsResolvedAndConfines()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Windows only: junctions and short names");
        using var sandbox = new Sandbox();
        var real = sandbox.NewDirectory("real");
        var below = Path.Combine(real, "below");
        Directory.CreateDirectory(below);
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), Path.Combine(below, "inside.png"));
        var outside = sandbox.NewDirectory("outside");
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), Path.Combine(outside, "x.png"));

        var junction = sandbox.Combine("junction");
        Skip.IfNot(RunCmd($"mklink /J \"{junction}\" \"{real}\""), "junctions cannot be created here");
        AssertConfined(sandbox, Path.Combine(junction, "below"), "inside.png", Path.Combine(outside, "x.png"));
        AssertConfined(sandbox, junction, Path.Combine("below", "inside.png"), Path.Combine(outside, "x.png"));

        var second = sandbox.Combine("second");
        if (RunCmd($"mklink /J \"{second}\" \"{junction}\""))
        {
            AssertConfined(sandbox, Path.Combine(second, "below"), "inside.png", Path.Combine(outside, "x.png"));
        }

        var symbolic = sandbox.Combine("symbolic");
        if (RunCmd($"mklink /D \"{symbolic}\" \"{junction}\""))
        {
            AssertConfined(sandbox, Path.Combine(symbolic, "below"), "inside.png", Path.Combine(outside, "x.png"));
        }

        var shortName = ShortPath(below);
        Skip.If(string.Equals(shortName, below, StringComparison.OrdinalIgnoreCase), "8.3 short names are disabled on this volume");
        AssertConfined(sandbox, shortName, "inside.png", Path.Combine(outside, "x.png"));
    }

    private static void AssertConfined(Sandbox sandbox, string root, string relativeMedia, string outsideFile)
    {
        var options = Fixtures.Options() with { MediaRoots = [root] };
        var viaRoot = Path.Combine(root, relativeMedia);
        var result = OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(viaRoot)), sandbox.Combine(Guid.NewGuid().ToString("N") + ".otioz"), options);
        Assert.Single(result.MediaEntries);
        Assert.Throws<BundleMediaOutsideRootException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(outsideFile)), sandbox.Combine(Guid.NewGuid().ToString("N") + ".otioz"), options));
    }

    private static bool RunCmd(string command)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c " + command) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    private static string ShortPath(string path)
    {
        var buffer = new System.Text.StringBuilder(1024);
        return GetShortPathNameW(path, buffer, buffer.Capacity) == 0 ? path : buffer.ToString();
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint GetShortPathNameW(string path, System.Text.StringBuilder shortPath, int length);

    [SkippableFact]
    public void MediaRootsConfineWhichFilesAreCopied()
    {
        using var sandbox = new Sandbox();
        var root = sandbox.NewDirectory("root");
        var inside = Path.Combine(root, "inside.png");
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), inside);
        var allowed = Fixtures.Options() with { MediaRoots = [root] };
        OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(inside)), sandbox.Combine("ok.otioz"), allowed);

        Assert.Throws<BundleMediaOutsideRootException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(Fixtures.Dark), sandbox.Combine("no.otioz"), allowed with { MediaBaseDirectory = Fixtures.Directory_ }));
        Assert.Throws<BundleMediaOutsideRootException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(Path.Combine(root, "..", Fixtures.Dark))), sandbox.Combine("no.otioz"), allowed));
        Assert.Throws<BundleMediaOutsideRootException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(root + "-sibling/x.png")), sandbox.Combine("no.otioz"), allowed));
        Assert.False(File.Exists(sandbox.Combine("no.otioz")));

        var linkedDirectory = Path.Combine(root, "linked");
        if (TryLink(linkedDirectory, Fixtures.Directory_))
        {
            Assert.Throws<BundleLinkException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(Path.Combine(linkedDirectory, Fixtures.Dark))), sandbox.Combine("no.otioz"), allowed));
        }
    }

    [SkippableFact]
    public void UnsafeMediaFileNamesAreRefusedOnWrite()
    {
        Skip.If(OperatingSystem.IsWindows(), "not applicable on Windows");
        using var sandbox = new Sandbox();
        foreach (var name in new[] { "CON.png", "back\\slash.png", "ends.", "bad:name.png" })
        {
            var file = sandbox.Combine(name);
            File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), file);
            Assert.Throws<BundleUnsafePathException>(() => OtioBundle.WriteOtiod(Fixtures.TimelineWith(MediaUrls.FileUrl(file)), sandbox.Combine("out.otiod"), Fixtures.Options()));
        }

        Assert.False(Directory.Exists(sandbox.Combine("out.otiod")));
    }

    [SkippableFact]
    public void RemoteAndNetworkUrlsAreNeverFetchedOrCopied()
    {
        using var sandbox = new Sandbox();
        foreach (var url in new[] { "http://127.0.0.1:1/a.mov", "https://example.com/a.mov", "ftp://example.com/a.mov", "file://example.com/share/a.mov", "smb://host/share/a.mov", "s3://bucket/a.mov" })
        {
            Assert.Throws<NotAFileOnDiskException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(url), sandbox.Combine("out.otioz"), Fixtures.Options()));
            var written = OtioBundle.WriteOtioz(Fixtures.TimelineWith(url), sandbox.Combine("missing.otioz"), Fixtures.Options(MediaReferencePolicy.MissingIfNotFile));
            Assert.Empty(written.MediaEntries);
            File.Delete(sandbox.Combine("missing.otioz"));
        }
    }

    [Theory]
    [InlineData("\\\\?\\UNC\\host\\share\\a.mov")]
    [InlineData("\\\\.\\pipe\\x")]
    [InlineData("\\??\\C:\\a.mov")]
    [InlineData("\\\\host\\share\\a.mov")]
    [InlineData("//host/share/a.mov")]
    [InlineData("C:\\a.mov")]
    [InlineData("/C:/dir/a.mov:stream")]
    [InlineData("C:/dir/a:b.mov")]
    [InlineData("dir/a?.mov")]
    [InlineData("/dir/a\\b.mov")]
    public void NetworkDeviceAndStreamPathsAreRejectedByTheClassifier(string decoded)
    {
        Assert.False(MediaPathRules.IsAcceptableDecoded(decoded));
    }

    [Theory]
    [InlineData("/dir/a.mov")]
    [InlineData("dir/a.mov")]
    [InlineData("/C:/dir/a.mov")]
    [InlineData("C:/dir/a.mov")]
    public void OrdinaryPathsPassTheClassifier(string decoded)
    {
        Assert.True(MediaPathRules.IsAcceptableDecoded(decoded));
    }

    [Theory]
    [InlineData("C:\\dir\\a.mov", true, true)]
    [InlineData("\\\\host\\share\\a.mov", true, false)]
    [InlineData("\\\\?\\C:\\a.mov", true, false)]
    [InlineData("/dir/a.mov", false, true)]
    [InlineData("C:\\a.mov", false, false)]
    public void ResolvedPathsMustBeADriveRootOnWindowsAndAbsoluteElsewhere(string full, bool windows, bool accepted)
    {
        Assert.Equal(accepted, MediaPathRules.IsAcceptableResolved(full, windows));
    }

    [SkippableFact]
    public void ManyThousandsOfSmallHighlyCompressedEntriesAreRefused()
    {
        using var sandbox = new Sandbox();
        var chunk = new byte[4000];
        var bundle = ZipFixture.Save(sandbox, ZipFixture.WithContent(archive =>
        {
            for (var index = 0; index < 99_990; index++)
            {
                ZipFixture.Add(archive, "media/" + index, chunk, CompressionLevel.SmallestSize);
            }
        }));
        var error = Bounded.Run(() => Assert.Throws<BundleLimitException>(() => OtioBundle.ReadOtioz(bundle)));
        Assert.Equal("MaxCompressionRatio", error.Limit);
    }

    [SkippableFact]
    public void ADeviceFileIsRefusedBeforeItIsOpened()
    {
        Skip.If(OperatingSystem.IsWindows(), "not applicable on Windows");
        using var sandbox = new Sandbox();
        Bounded.Run(() => Assert.Throws<NotAFileOnDiskException>(() => OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl("/dev/null")), sandbox.Combine("out.otioz"), Fixtures.Options())));
        Assert.False(File.Exists(sandbox.Combine("out.otioz")));
    }

    [SkippableFact]
    public void AFailedCopyRemovesTheTemporaryArchiveAndDirectory()
    {
        using var sandbox = new Sandbox();
        var media = sandbox.Combine("shot.png");
        File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), media);
        foreach (var format in new[] { "otioz", "otiod" })
        {
            var opens = 0;
            var options = Fixtures.Options() with
            {
                BeforeOpen = path =>
                {
                    if (++opens == 2 && path == media)
                    {
                        File.Delete(media);
                    }
                },
            };
            var target = sandbox.Combine("out." + format);
            Assert.Throws<NotAFileOnDiskException>(() => format == "otioz"
                ? OtioBundle.WriteOtioz(Fixtures.TimelineWith(MediaUrls.FileUrl(media)), target, options)
                : OtioBundle.WriteOtiod(Fixtures.TimelineWith(MediaUrls.FileUrl(media)), target, options));
            Assert.Equal(2, opens);
            Assert.Empty(Directory.EnumerateFileSystemEntries(sandbox.Path));
            File.Copy(Path.Combine(Fixtures.Directory_, Fixtures.Dark), media);
        }
    }

    [SkippableFact]
    public void OptionsAreImmutableAndTheSharedDefaultsCannotBeChanged()
    {
        Assert.Same(BundleLimits.Default, BundleLimits.Default);
        Assert.Same(BundleReadOptions.Default, BundleReadOptions.Default);
        Assert.Same(BundleWriteOptions.Default, BundleWriteOptions.Default);
        var derived = BundleLimits.Default with { MaxEntries = 5 };
        Assert.Equal(5, derived.MaxEntries);
        Assert.Equal(100_000, BundleLimits.Default.MaxEntries);
        foreach (var type in new[] { typeof(BundleLimits), typeof(BundleReadOptions), typeof(BundleWriteOptions), typeof(BundleWriteResult) })
        {
            foreach (var property in type.GetProperties().Where(property => property.SetMethod is not null && property.Name != "EqualityContract"))
            {
                Assert.Contains(property.SetMethod!.ReturnParameter.GetRequiredCustomModifiers(), modifier => modifier.FullName == "System.Runtime.CompilerServices.IsExternalInit");
            }
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => BundleLimits.Default with { MaxEntries = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => BundleLimits.Default with { MaxEntryBytes = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => BundleLimits.Default with { MaxTotalBytes = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => BundleLimits.Default with { MaxCompressionRatio = 0 });
        var roots = new List<string> { "a" };
        var options = new BundleWriteOptions { MediaRoots = roots };
        roots.Add("b");
        Assert.Equal(["a"], options.MediaRoots);
    }

    [Theory]
    [InlineData("media/clip.mov", true)]
    [InlineData("media/clip with spaces.mov", true)]
    [InlineData("media/caf\u00e9.mov", true)]
    [InlineData("content.otio", true)]
    [InlineData("media/", true)]
    [InlineData("media/.hidden", true)]
    [InlineData("media/CONSOLE.mov", true)]
    [InlineData("media/a.b.c", true)]
    [InlineData("", false)]
    [InlineData("a//b", false)]
    [InlineData("a/../b", false)]
    [InlineData("./a", false)]
    [InlineData("a/.", false)]
    public void EntryNameValidationAcceptsOrdinaryNamesOnly(string name, bool valid)
    {
        if (valid)
        {
            Assert.NotEmpty(EntryNames.SplitPath(name, true, out _));
        }
        else
        {
            Assert.Throws<BundleUnsafePathException>(() => EntryNames.SplitPath(name, true, out _));
        }
    }

    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.Cdecl)]
    private delegate int LinkFunction([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string existing, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string created);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string created, string existing, IntPtr security);

    private static bool TryHardLink(string created, string existing)
    {
        if (OperatingSystem.IsWindows())
        {
            return CreateHardLinkW(created, existing, IntPtr.Zero);
        }

        var export = System.Runtime.InteropServices.NativeLibrary.GetExport(System.Runtime.InteropServices.NativeLibrary.GetMainProgramHandle(), "link");
        return System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer<LinkFunction>(export)(existing, created) == 0;
    }

    private static bool TryLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static bool TryLinkFile(string link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
