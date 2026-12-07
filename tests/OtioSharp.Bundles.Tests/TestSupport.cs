using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace OtioSharp.Bundles.Tests;

internal sealed class Sandbox : IDisposable
{
    internal Sandbox()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "otio-bundles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    internal string Path { get; }

    internal string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    internal string NewDirectory(string name)
    {
        var path = Combine(name);
        Directory.CreateDirectory(path);
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, true);
        }
        catch (IOException)
        {
        }
    }
}

internal static class Fixtures
{
    internal const string Dark = "OpenTimelineIO@3xDark.png";
    internal const string Light = "OpenTimelineIO@3xLight.png";

    private static readonly Lazy<string> RootPath = new(FindRoot);

    internal static string Root => RootPath.Value;

    internal static string Directory_ => System.IO.Path.Combine(Root, "fixtures");

    internal static string PathOf(string relative) => System.IO.Path.Combine(Root, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));

    internal static string FixturesUrl => MediaUrls.FileUrl(Directory_);

    internal static OtioObject Load(string relative)
    {
        var text = File.ReadAllText(PathOf(relative)).Replace("@@FIXTURES_URL@@", FixturesUrl, StringComparison.Ordinal);
        return OtioObject.ReadString(text);
    }

    internal static Timeline MixedTimeline() => (Timeline)Load("inputs/mixed_paths.otio");

    internal static BundleWriteOptions Options(MediaReferencePolicy policy = MediaReferencePolicy.ErrorIfNotFile) =>
        new() { MediaBaseDirectory = Directory_, MediaPolicy = policy, AllowAnyLocalFile = true };

    internal static Timeline TimelineWith(params string[] urls)
    {
        var timeline = MixedTimeline();
        var index = 0;
        foreach (var clip in timeline.FindClips())
        {
            clip.MediaReference = new ExternalReference { TargetUrl = urls[index++ % urls.Length] };
        }

        return timeline;
    }

    internal static IReadOnlyList<string> TargetUrls(OtioObject root) =>
        MediaPlanner.ClipsOf(root).Select(clip => clip.MediaReference is ExternalReference external ? external.TargetUrl : "<" + clip.MediaReference?.GetType().Name + ">").ToList();

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = System.IO.Path.Combine(directory.FullName, "tests", "ParityBundles", "expected", "manifest.json");
            if (File.Exists(candidate))
            {
                return System.IO.Path.Combine(directory.FullName, "tests", "ParityBundles");
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("tests/ParityBundles/expected/manifest.json not found");
    }
}

internal static class Bounded
{
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    internal static T Run<T>(Func<T> action)
    {
        var task = Task.Run(action);
        Assert.True(task.Wait(Limit), "the operation did not finish within the time bound");
        return task.Result;
    }

    internal static void Run(Action action) => Run(() =>
    {
        action();
        return 0;
    });
}

internal static class ZipFixture
{
    internal static readonly byte[] MinimalContent = Encoding.UTF8.GetBytes(new Timeline { Name = "t" }.ToJson());

    internal static byte[] Build(Action<ZipArchive> fill)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            fill(archive);
        }

        return buffer.ToArray();
    }

    internal static byte[] WithContent(Action<ZipArchive>? extra = null, byte[]? content = null) => Build(archive =>
    {
        Add(archive, "version.txt", Encoding.ASCII.GetBytes("1.0.0"));
        Add(archive, "content.otio", content ?? MinimalContent);
        extra?.Invoke(archive);
    });

    internal static ZipArchiveEntry Add(ZipArchive archive, string name, byte[] data, CompressionLevel level = CompressionLevel.Optimal)
    {
        var entry = archive.CreateEntry(name, level);
        using var stream = entry.Open();
        stream.Write(data);
        return entry;
    }

    internal static string Save(Sandbox sandbox, byte[] bytes, string name = "bundle.otioz")
    {
        var path = sandbox.Combine(name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    internal static void PatchUncompressedSize(byte[] zip, string name, uint size)
    {
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var patched = 0;
        for (var index = 0; index + 46 < zip.Length; index++)
        {
            var signature = BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(index));
            if (signature == 0x02014b50 && zip.AsSpan(index + 46, nameBytes.Length).SequenceEqual(nameBytes))
            {
                BinaryPrimitives.WriteUInt32LittleEndian(zip.AsSpan(index + 24), size);
                patched++;
            }
            else if (signature == 0x04034b50 && zip.AsSpan(index + 30, nameBytes.Length).SequenceEqual(nameBytes))
            {
                BinaryPrimitives.WriteUInt32LittleEndian(zip.AsSpan(index + 22), size);
                patched++;
            }
        }

        Assert.Equal(2, patched);
    }

    internal static int UnixLink => unchecked((int)(0xA1FFu << 16));
}
