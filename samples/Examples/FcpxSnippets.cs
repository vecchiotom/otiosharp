using OtioSharp;
using OtioSharp.Adapters.Fcpx;

namespace Examples;

public static class FcpxSnippets
{
    public static void ReadAndWriteFcpx()
    {
        #region readme:fcpx
        using var timeline = new Timeline { Name = "my cut" };
        var track = new Track { Name = "V1", Kind = "Video" };
        timeline.Tracks.Children.Add(track);
        track.Children.Add(new Clip
        {
            Name = "shot 1",
            SourceRange = new TimeRange(new RationalTime(0, 24), new RationalTime(48, 24)),
            MediaReference = new ExternalReference
            {
                TargetUrl = "file:///media/shot1.mov",
                AvailableRange = new TimeRange(new RationalTime(0, 24), new RationalTime(240, 24)),
            },
        });

        string xml = Fcpx.Write(timeline);
        using var fromXml = Fcpx.AsTimeline(Fcpx.ReadString(xml));
        Console.WriteLine($"{fromXml.FindClips().Count} clip, {fromXml.Duration.ToSeconds()} s");
        #endregion
    }
}
