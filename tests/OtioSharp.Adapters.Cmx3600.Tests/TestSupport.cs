namespace OtioSharp.Adapters.Cmx3600.Tests;

internal static class TestSupport
{
    internal static string Fixture(string name) => ParityManifest.PathOf("fixtures/" + name);

    internal static Timeline ReadFixture(string name, double rate = 24, bool ignoreMismatch = false) =>
        Cmx3600.ReadFile(Fixture(name), new Cmx3600ReadOptions { Rate = rate, IgnoreTimecodeMismatch = ignoreMismatch });

    internal static Timeline Read(string edl, double rate = 24) =>
        Cmx3600.ReadString(edl, new Cmx3600ReadOptions { Rate = rate });

    internal static Track TrackAt(Timeline timeline, int index) => (Track)timeline.Tracks.Children[index];

    internal static Composable ChildAt(Timeline timeline, int track, int index) => TrackAt(timeline, track).Children[index];

    internal static Clip ClipAt(Timeline timeline, int track, int index) => (Clip)ChildAt(timeline, track, index);

    internal static RationalTime Frames(double frames, double rate = 24) => new(frames, rate);

    internal static RationalTime Tc(string timecode, double rate = 24) => RationalTime.FromTimecode(timecode, rate);

    internal static TimeRange Range(double start, double duration, double rate = 24) => new(new RationalTime(start, rate), new RationalTime(duration, rate));

    internal static Clip MakeClip(string? name, string? url, double start, double duration, string? reel = null, double rate = 24)
    {
        var clip = new Clip { SourceRange = Range(start, duration, rate) };
        if (name is not null)
        {
            clip.Name = name;
        }

        if (url is not null)
        {
            clip.MediaReference = new ExternalReference { TargetUrl = url };
        }

        if (reel is not null)
        {
            clip.Metadata["cmx_3600"] = new Dictionary<string, object?> { ["reel"] = reel };
        }

        return clip;
    }

    internal static Timeline MakeTimeline(string name, params Composable[] children)
    {
        var track = new Track { Name = "V" };
        foreach (var child in children)
        {
            track.Children.Add(child);
        }

        var timeline = new Timeline { Name = name };
        timeline.Tracks.Children.Add(track);
        return timeline;
    }

    internal static Transition MakeTransition(double inOffset, double outOffset) =>
        new() { InOffset = Frames(inOffset), OutOffset = Frames(outOffset) };

    internal static string Write(Timeline timeline, Cmx3600Style style = Cmx3600Style.Avid, double? rate = null, int? reelLength = 8) =>
        Cmx3600.Write(timeline, new Cmx3600WriteOptions { Style = style, Rate = rate, ReelNameLength = reelLength });
}
