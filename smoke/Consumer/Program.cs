using OtioSharp;
using OtioSharp.Adapters.Cmx3600;
using OtioSharp.Bundles;

if (args.Length != 2)
{
    Console.Error.WriteLine("usage: Consumer <file.otio> <file.edl>");
    return 2;
}

using var timeline = OtioObject.ReadFile(args[0]);
var json = timeline.ToJson();
using var again = OtioObject.ReadString(json);
if (!json.Contains("Timeline.1") || json != again.ToJson())
{
    Console.Error.WriteLine("round trip failed");
    return 1;
}

var edl = Cmx3600.ReadFile(args[1]);
var written = Cmx3600.Write(edl);
var reread = Cmx3600.ReadString(written);
var names = reread.FindClips().Select(clip => clip.Name).ToArray();
if (edl.Tracks.Children.Count != 1 || !names.SequenceEqual(["first", "second"]) || !written.Contains("* FROM CLIP NAME:  second"))
{
    Console.Error.WriteLine("EDL round trip failed");
    return 1;
}

var work = Directory.CreateTempSubdirectory("otio-bundle-smoke-");
try
{
    File.WriteAllBytes(Path.Combine(work.FullName, "shot.mov"), [1, 2, 3, 4]);
    using var cut = new Timeline { Name = "bundle" };
    var cutTrack = new Track { Name = "V1" };
    cut.Tracks.Children.Add(cutTrack);
    cutTrack.Children.Add(new Clip { Name = "shot", MediaReference = new ExternalReference { TargetUrl = "shot.mov" } });
    var bundleOptions = new BundleWriteOptions { MediaBaseDirectory = work.FullName, MediaRoots = [work.FullName] };
    var zipPath = Path.Combine(work.FullName, "cut.otioz");
    var dirPath = Path.Combine(work.FullName, "cut.otiod");
    OtioBundle.WriteOtioz(cut, zipPath, bundleOptions);
    OtioBundle.WriteOtiod(cut, dirPath, bundleOptions);
    var unpacked = Directory.CreateDirectory(Path.Combine(work.FullName, "unpacked")).FullName;
    using var fromZip = (Timeline)OtioBundle.ExtractOtioz(zipPath, unpacked);
    using var fromDirectory = (Timeline)OtioBundle.ReadOtiod(dirPath);
    var zipUrl = ((ExternalReference)fromZip.FindClips()[0].MediaReference!).TargetUrl;
    var dirUrl = ((ExternalReference)fromDirectory.FindClips()[0].MediaReference!).TargetUrl;
    if (zipUrl != "media/shot.mov" || dirUrl != "media/shot.mov"
        || !File.ReadAllBytes(Path.Combine(unpacked, "media", "shot.mov")).SequenceEqual(new byte[] { 1, 2, 3, 4 })
        || !File.ReadAllBytes(Path.Combine(dirPath, "media", "shot.mov")).SequenceEqual(new byte[] { 1, 2, 3, 4 }))
    {
        Console.Error.WriteLine("bundle round trip failed");
        return 1;
    }
}
finally
{
    work.Delete(true);
}

Console.WriteLine($"OpenTimelineIO {OtioObject.NativeVersion}: read {args[0]} ({json.Length} bytes) and {args[1]} ({written.Length} bytes of EDL) on {System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}");
return 0;
