using OtioSharp;
using OtioSharp.Bundles;

namespace Examples;

public static class BundleSnippets
{
    public static void WriteAndReadBundle()
    {
        #region readme:bundles
        var work = Directory.CreateTempSubdirectory("otio-bundle-");
        File.WriteAllBytes(Path.Combine(work.FullName, "shot1.mov"), [0, 1, 2, 3]);

        using var timeline = new Timeline { Name = "hand-off" };
        var track = new Track { Name = "V1", Kind = "Video" };
        timeline.Tracks.Children.Add(track);
        track.Children.Add(new Clip { Name = "shot 1", MediaReference = new ExternalReference { TargetUrl = "shot1.mov" } });

        var bundle = Path.Combine(work.FullName, "hand-off.otioz");
        OtioBundle.WriteOtioz(timeline, bundle, new BundleWriteOptions { MediaBaseDirectory = work.FullName, MediaRoots = [work.FullName] });

        using var packed = (Timeline)OtioBundle.ReadOtioz(bundle);
        var reference = (ExternalReference)packed.FindClips()[0].MediaReference!;
        Console.WriteLine(reference.TargetUrl);
        work.Delete(true);
        #endregion
    }
}
