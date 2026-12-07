using OtioSharp;

namespace Examples;

public static class Snippets
{
    public static void ReadFile()
    {
        #region readme:read-file
        using var timeline = (Timeline)OtioObject.ReadFile("simple_cut.otio");
        Console.WriteLine($"{timeline.Name}: {timeline.Duration.ToSeconds()} s");
        #endregion
    }

    public static void WalkTimeline()
    {
        #region readme:walk-timeline
        using var timeline = (Timeline)OtioObject.ReadFile("simple_cut.otio");
        foreach (var child in timeline.Tracks.Children)
        {
            if (child is not Track track)
            {
                continue;
            }

            Console.WriteLine($"{track.Name} ({track.Kind})");
            for (var i = 0; i < track.Children.Count; i++)
            {
                if (track.Children[i] is Clip clip)
                {
                    var range = track.RangeOfChildAtIndex(i);
                    Console.WriteLine($"  {clip.Name} starts at {range.StartTime.ToTimecode(24)} for {range.Duration.Value} frames");
                }
            }
        }
        #endregion
    }

    public static void BuildAndWrite()
    {
        #region readme:build-and-write
        using var timeline = new Timeline { Name = "my cut" };
        var track = new Track { Name = "V1", Kind = "Video" };
        timeline.Tracks.Children.Add(track);

        var clip = new Clip
        {
            Name = "shot 1",
            SourceRange = new TimeRange(new RationalTime(10, 24), new RationalTime(48, 24)),
            MediaReference = new ExternalReference
            {
                TargetUrl = "file:///media/shot1.mov",
                AvailableRange = new TimeRange(new RationalTime(0, 24), new RationalTime(240, 24)),
            },
        };
        track.Children.Add(clip);

        File.WriteAllText("my_cut.otio", timeline.ToJson());
        Console.WriteLine($"duration: {timeline.Duration.ToSeconds()} s");
        #endregion
    }

    public static void ReadWithLimits()
    {
        #region readme:read-limits
        var limits = new OtioReadOptions { MaxDepth = 64, MaxBytes = 16 };
        try
        {
            using var untrusted = OtioObject.ReadFile("simple_cut.otio", limits);
        }
        catch (OtioException error) when (error.Code == OtioReadOptions.DocumentTooLargeCode)
        {
            Console.WriteLine($"refused: code {error.Code}");
        }
        #endregion
    }
}
