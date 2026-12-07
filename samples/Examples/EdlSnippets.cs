#if HAS_EDL_ADAPTER
using OtioSharp;
using OtioSharp.Adapters.Cmx3600;

namespace Examples;

public static class EdlSnippets
{
    public static void ReadAndWriteEdl()
    {
        #region readme:edl
        using var timeline = new Timeline { Name = "my cut" };
        var track = new Track { Name = "V1", Kind = "Video" };
        timeline.Tracks.Children.Add(track);
        track.Children.Add(new Clip
        {
            Name = "shot 1",
            SourceRange = new TimeRange(new RationalTime(86400, 24), new RationalTime(48, 24)),
            MediaReference = new ExternalReference { TargetUrl = "file:///media/shot1.mov" },
        });

        File.WriteAllText("cut.edl", Cmx3600.Write(timeline, new Cmx3600WriteOptions { Style = Cmx3600Style.Avid }));

        using var fromEdl = Cmx3600.ReadFile("cut.edl", new Cmx3600ReadOptions { Rate = 24 });
        Console.WriteLine($"{fromEdl.FindClips().Count} clip, {fromEdl.Duration.ToSeconds()} s");
        #endregion
    }
}
#endif
