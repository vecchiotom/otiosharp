using Xunit;
using static OtioSharp.Adapters.Fcpx.Tests.TestSupport;

namespace OtioSharp.Adapters.Fcpx.Tests;

public class UpstreamPortTests
{
    private static readonly string[][] VideoClipNames =
    [
        ["IMG_0715", "", "compound_clip_1", "IMG_0233", "IMG_0687", "IMG_0268", "compound_clip_1"],
        ["", "IMG_0513", "", "IMG_0268", "IMG_0740"],
        ["", "IMG_0857"],
    ];

    private static IEnumerable<Track> TracksOfKind(Timeline timeline, string kind) =>
        timeline.Tracks.Children.Cast<Track>().Where(track => track.Kind == kind);

    private static void AssertSampleTimeline(Timeline timeline)
    {
        Assert.Equal(4, timeline.Tracks.Children.Count);
        Assert.Equal(3, TracksOfKind(timeline, "Video").Count());
        Assert.Single(TracksOfKind(timeline, "Audio"));
        var video = TracksOfKind(timeline, "Video").ToList();
        for (var index = 0; index < video.Count; index++)
        {
            Assert.Equal(VideoClipNames[index], video[index].Children.Select(child => child.Name).ToArray());
        }
    }

    [Fact]
    public void Library_roundtrip()
    {
        var container = Fcpx.ReadFile(Fixture("fcpx_library.fcpxml"), Drop);
        AssertSampleTimeline(First(container));
        var written = Fcpx.Write(container);
        Assert.NotNull(written);
        var reread = Fcpx.ReadString(written);
        Assert.True(container.IsEquivalentTo(reread));
    }

    [Fact]
    public void Event_roundtrip()
    {
        var container = Fcpx.ReadFile(Fixture("fcpx_event.fcpxml"), Drop);
        AssertSampleTimeline(First(container));
        var reread = Fcpx.ReadString(Fcpx.Write(container));
        Assert.True(container.IsEquivalentTo(reread));
    }

    [Fact]
    public void Project_roundtrip()
    {
        var timeline = Fcpx.ReadFile(Fixture("fcpx_project.fcpxml"), Drop);
        Assert.IsType<Timeline>(timeline);
        AssertSampleTimeline((Timeline)timeline);
        var reread = Fcpx.ReadString(Fcpx.Write(timeline));
        Assert.True(timeline.IsEquivalentTo(reread));
    }

    [Fact]
    public void Clips_roundtrip()
    {
        var container = Fcpx.ReadFile(Fixture("fcpx_clips.fcpxml"), Drop);
        var reread = Fcpx.ReadString(Fcpx.Write(container));
        Assert.True(container.IsEquivalentTo(reread));
    }

    [Fact]
    public void Format_names_are_never_probed_from_media()
    {
        var path = Path.Combine(Path.GetTempPath(), "fcpx-probe-" + Guid.NewGuid().ToString("N") + ".mov");
        File.WriteAllText(path, "not a movie");
        try
        {
            var timeline = MakeTimeline("t", MakeClip("c", new Uri(path).AbsoluteUri, 0, 24));
            var xml = Fcpx.Write(timeline);
            Assert.Contains("<format id=\"r1\" frameDuration=\"25/600s\" name=\"\"", xml);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Rates_are_the_integer_part_of_the_frame_duration_as_upstream_reads_them()
    {
        var timeline = (Timeline)Fcpx.ReadString(Minimal("offset=\"0s\" duration=\"2s\"").Replace("1/25s", "1001/30000s"));
        Assert.Equal(29, ((Track)timeline.Tracks.Children[0]).Children[0].Duration.Rate);
    }
}
