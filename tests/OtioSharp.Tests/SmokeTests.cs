using Xunit;

namespace OtioSharp.Tests;

public class SmokeTests
{
    private static string ExpectedCoreVersion()
    {
        var path = Path.Combine(TestPaths.SampleData(), "..", "..", "OTIO_VERSION.json");
        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        return string.Join('.', document.RootElement.GetProperty("version").EnumerateArray().Select(part => part.GetString()));
    }

    [Fact]
    public void Native_version_matches_the_pinned_submodule()
    {
        Assert.Equal(ExpectedCoreVersion(), OtioObject.NativeVersion);
    }

    [Fact]
    public void Abi_version_matches_what_the_managed_side_expects()
    {
        Assert.Equal(NativeAbi.Expected, NativeMethods.AbiVersion());
        Assert.Throws<OtioException>(() => NativeAbi.Verify(NativeAbi.Expected + 1));
    }

    [Fact]
    public void Simple_cut_content_matches_the_source_file()
    {
        using var root = OtioObject.ReadFile(TestPaths.Sample("simple_cut.otio"));

        var timeline = Assert.IsType<Timeline>(root);
        Assert.Equal("Figure 1 - Simple Cut List", timeline.Name);
        using var tracks = timeline.Tracks;
        Assert.Single(tracks.Children);
        using var track = Assert.IsType<Track>(tracks.Children[0]);
        Assert.Equal("Track-001", track.Name);
        Assert.Equal("Video", track.Kind);
        var clips = track.Children.Cast<Clip>().ToList();
        Assert.Equal(new[] { "Clip-001", "Clip-002", "Clip-003", "Clip-004" }, clips.Select(clip => clip.Name));
        Assert.Equal(new double[] { 3, 6, 4, 6 }, clips.Select(clip => clip.Duration.Value));
        Assert.All(clips, clip => Assert.Equal(24, clip.Duration.Rate));
        Assert.Equal(new RationalTime(19, 24), timeline.Duration);
        Assert.Equal(new TimeRange(new RationalTime(9, 24), new RationalTime(4, 24)), track.RangeOfChildAtIndex(2));
        using var lastReference = clips[3].MediaReference;
        var external = Assert.IsType<ExternalReference>(lastReference);
        Assert.Equal("file:///folder/credits.mov", external.TargetUrl);
        Assert.Equal(new TimeRange(new RationalTime(100, 24), new RationalTime(6, 24)), external.AvailableRange);
    }

    [Fact]
    public void Simple_cut_reserialization_carries_the_source_content()
    {
        using var root = OtioObject.ReadFile(TestPaths.Sample("simple_cut.otio"));

        var json = root.ToJson();

        Assert.False(string.IsNullOrWhiteSpace(json));
        using var written = System.Text.Json.JsonDocument.Parse(json);
        Assert.Equal("Timeline.1", written.RootElement.GetProperty("OTIO_SCHEMA").GetString());
        Assert.Equal("Figure 1 - Simple Cut List", written.RootElement.GetProperty("name").GetString());
        foreach (var name in new[] { "Clip-001", "Clip-002", "Clip-003", "Clip-004" })
        {
            Assert.Contains($"\"name\": \"{name}\"", json);
        }
    }
}
