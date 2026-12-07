using System.IO.Compression;
using System.Text.Json;

namespace OtioSharp.Bundles.Tests;

public class ParityTests
{
    public static IEnumerable<object[]> CaseIds() => Manifest().Select(entry => new object[] { entry.GetProperty("id").GetString()! });

    [Fact]
    public void ManifestCoversEveryKindOfBundleOperation()
    {
        var cases = Manifest();
        Assert.True(cases.Count >= 20);
        foreach (var kind in new[] { "write.otioz", "write.otiod", "dryrun.otioz", "read.otioz", "read.otiod" })
        {
            Assert.Contains(cases, entry => Kind(entry) == kind);
        }

        Assert.Contains(cases, entry => entry.TryGetProperty("deviation", out _));
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void MatchesThePythonAdapter(string id)
    {
        var entry = Manifest().Single(candidate => candidate.GetProperty("id").GetString() == id);
        using var sandbox = new Sandbox();
        switch (Kind(entry))
        {
            case "write.otioz":
            case "write.otiod":
                CheckWrite(entry, sandbox);
                break;
            case "dryrun.otioz":
                CheckDryRun(entry, sandbox);
                break;
            case "read.otioz":
                CheckRead(entry, OtioBundle.ReadOtioz(Fixtures.PathOf(entry.GetProperty("input").GetString()!)), null);
                break;
            case "read.otiod":
                CheckReadDirectory(entry, sandbox);
                break;
            default:
                throw new InvalidOperationException("unknown case kind " + Kind(entry));
        }
    }

    private static void CheckWrite(JsonElement entry, Sandbox sandbox)
    {
        var format = entry.GetProperty("format").GetString()!;
        var input = Fixtures.Load(entry.GetProperty("input").GetString()!);
        var before = input.ToJson();
        var options = Options(entry);
        var target = sandbox.Combine("out." + format);
        var expect = entry.GetProperty("expect");
        if (expect.GetProperty("type").GetString() == "error")
        {
            CheckError(entry, expect, () => Write(format, input, target, options), format, target);
            return;
        }

        Write(format, input, target, options);
        Assert.Equal(before, input.ToJson());
        if (entry.TryGetProperty("deviation", out _))
        {
            CheckDeduplicated(expect, format, target);
            return;
        }

        var expectedEntries = expect.GetProperty("entries").EnumerateArray().Select(item => item.GetString()!).ToList();
        var actual = format == "otioz" ? ZipEntries(target) : DirectoryEntries(target);
        Assert.Equal(format == "otioz" ? expectedEntries : expectedEntries.Order().ToList(), format == "otioz" ? actual : actual.Order().ToList());
        foreach (var name in expectedEntries.Where(name => name.StartsWith("media/", StringComparison.Ordinal)))
        {
            Assert.Equal(File.ReadAllBytes(Path.Combine(Fixtures.Directory_, name["media/".Length..])), ReadBytes(format, target, name));
        }

        if (format == "otioz")
        {
            Assert.Equal(expect.GetProperty("version").GetString(), System.Text.Encoding.ASCII.GetString(ReadBytes(format, target, "version.txt")));
        }

        var written = format == "otioz" ? OtioBundle.ReadOtioz(target) : OtioBundle.ReadOtiod(target);
        var expectedContent = OtioObject.ReadString(Substitute(File.ReadAllText(Fixtures.PathOf(expect.GetProperty("content").GetString()!))));
        Assert.True(expectedContent.IsEquivalentTo(written), "content.otio differs from the Python adapter output");
    }

    private static void CheckDeduplicated(JsonElement expect, string format, string target)
    {
        var oracleMedia = expect.GetProperty("entries").EnumerateArray().Select(item => item.GetString()!).Where(name => name.StartsWith("media/", StringComparison.Ordinal)).ToList();
        var ourMedia = (format == "otioz" ? ZipEntries(target) : DirectoryEntries(target)).Where(name => name.StartsWith("media/", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, oracleMedia.Count);
        var stored = Assert.Single(ourMedia);
        Assert.Contains(stored, oracleMedia);
        Assert.Equal(File.ReadAllBytes(Path.Combine(Fixtures.Directory_, stored["media/".Length..])), ReadBytes(format, target, stored));
        var expectedContent = File.ReadAllText(Fixtures.PathOf(expect.GetProperty("content").GetString()!));
        foreach (var name in oracleMedia)
        {
            expectedContent = expectedContent.Replace("\"" + name + "\"", "\"" + stored + "\"", StringComparison.Ordinal);
        }

        var written = format == "otioz" ? OtioBundle.ReadOtioz(target) : OtioBundle.ReadOtiod(target);
        Assert.True(OtioObject.ReadString(Substitute(expectedContent)).IsEquivalentTo(written), "content.otio differs from the Python adapter output beyond the deduplicated reference");
    }

    private static void CheckError(JsonElement entry, JsonElement expect, Action write, string format, string target)
    {
        var python = expect.GetProperty("python").GetString();
        if (entry.TryGetProperty("deviation", out _))
        {
            Assert.Equal("OTIOError", python);
            write();
            var urls = Fixtures.TargetUrls(format == "otioz" ? OtioBundle.ReadOtioz(target) : OtioBundle.ReadOtiod(target));
            Assert.Single(urls.Distinct());
            var stored = Assert.Single(format == "otioz" ? ZipEntries(target) : DirectoryEntries(target), name => name.StartsWith("media/", StringComparison.Ordinal));
            Assert.Equal(File.ReadAllBytes(Path.Combine(Fixtures.Directory_, stored["media/".Length..])), ReadBytes(format, target, stored));
            Assert.Equal(stored, urls[0]);
            return;
        }

        var expected = python switch
        {
            "NotAFileOnDisk" => typeof(NotAFileOnDiskException),
            "OTIOError" => typeof(BundleNameCollisionException),
            _ => throw new InvalidOperationException("unmapped Python error " + python),
        };
        var error = Assert.ThrowsAny<BundleException>(write);
        Assert.IsType(expected, error);
    }

    private static void CheckDryRun(JsonElement entry, Sandbox sandbox)
    {
        var input = Fixtures.Load(entry.GetProperty("input").GetString()!);
        var result = OtioBundle.WriteOtioz(input, sandbox.Combine("dry.otioz"), Options(entry) with { DryRun = true });
        Assert.Equal(entry.GetProperty("expect").GetProperty("size").GetInt64(), result.MediaBytes);
        Assert.False(File.Exists(sandbox.Combine("dry.otioz")));
    }

    private static void CheckReadDirectory(JsonElement entry, Sandbox sandbox)
    {
        var options = entry.GetProperty("options");
        var name = options.TryGetProperty("bundle_directory", out var custom) ? custom.GetString()! : "bundle.otiod";
        var directory = sandbox.NewDirectory(name);
        File.Copy(Fixtures.PathOf(entry.GetProperty("input").GetString()!), Path.Combine(directory, "content.otio"));
        var absolute = options.GetProperty("absolute_media_reference_paths").GetBoolean();
        var result = OtioBundle.ReadOtiod(directory, new BundleReadOptions { AbsoluteMediaReferencePaths = absolute });
        var bundleUrl = MediaUrls.FileUrl(directory);
        if (entry.GetProperty("expect").TryGetProperty("bundle_url_tail", out var tail))
        {
            var ours = bundleUrl[(bundleUrl.LastIndexOf('/') + 1)..];
            Assert.Equal(tail.GetString(), Uri.UnescapeDataString(ours));
            Assert.DoesNotContain('#', ours);
            if (!OperatingSystem.IsWindows())
            {
                var form = entry.GetProperty("expect").GetProperty("bundle_url_form").GetString()!;
                Assert.StartsWith(form[..form.IndexOf("{path}", StringComparison.Ordinal)], bundleUrl, StringComparison.Ordinal);
                Assert.Equal(form.Replace("{path}", directory, StringComparison.Ordinal), Uri.UnescapeDataString(bundleUrl));
            }

            Assert.All(Fixtures.TargetUrls(result), url => Assert.StartsWith(bundleUrl + "/media/", url, StringComparison.Ordinal));
        }

        CheckRead(entry, result, bundleUrl);
    }

    private static void CheckRead(JsonElement entry, OtioObject result, string? bundleUrl)
    {
        var text = Substitute(File.ReadAllText(Fixtures.PathOf(entry.GetProperty("expect").GetProperty("file").GetString()!)));
        if (bundleUrl is not null)
        {
            text = text.Replace("@@BUNDLE_URL@@", bundleUrl, StringComparison.Ordinal);
        }

        Assert.True(OtioObject.ReadString(text).IsEquivalentTo(result), "the timeline differs from the Python adapter output");
    }

    private static void Write(string format, OtioObject input, string target, BundleWriteOptions options)
    {
        if (format == "otioz")
        {
            OtioBundle.WriteOtioz(input, target, options);
        }
        else
        {
            OtioBundle.WriteOtiod(input, target, options);
        }
    }

    private static BundleWriteOptions Options(JsonElement entry) =>
        Fixtures.Options(Enum.Parse<MediaReferencePolicy>(entry.GetProperty("options").GetProperty("media_policy").GetString()!));

    private static string Substitute(string text) => text.Replace("@@FIXTURES_URL@@", Fixtures.FixturesUrl, StringComparison.Ordinal);

    private static List<string> ZipEntries(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        return archive.Entries.Select(item => item.FullName).ToList();
    }

    private static List<string> DirectoryEntries(string path) =>
        Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(path, file).Replace('\\', '/')).ToList();

    private static byte[] ReadBytes(string format, string path, string name)
    {
        if (format == "otiod")
        {
            return File.ReadAllBytes(Path.Combine(path, name.Replace('/', Path.DirectorySeparatorChar)));
        }

        using var archive = ZipFile.OpenRead(path);
        using var stream = archive.GetEntry(name)!.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string Kind(JsonElement entry)
    {
        var kind = entry.GetProperty("kind").GetString()!;
        return kind + "." + entry.GetProperty("format").GetString();
    }

    private static List<JsonElement> Manifest()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Fixtures.PathOf("expected/manifest.json")));
        return document.RootElement.GetProperty("cases").EnumerateArray().Select(item => item.Clone()).ToList();
    }
}
