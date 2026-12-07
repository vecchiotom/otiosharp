using OtioSharp;
using OtioSharp.Adapters.Cmx3600;
using OtioSharp.Adapters.Fcpx;

if (args.Length != 3)
{
    Console.Error.WriteLine("usage: Consumer <file.otio> <file.edl> <file.fcpxml>");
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

var project = Fcpx.AsTimeline(Fcpx.ReadFile(args[2]));
var projectXml = Fcpx.Write(project);
var projectNames = Fcpx.AsTimeline(Fcpx.ReadString(projectXml)).FindClips().Select(clip => clip.Name).ToArray();
if (!projectNames.SequenceEqual(["first", "second"]) || !projectXml.Contains("<spine>"))
{
    Console.Error.WriteLine("FCPXML round trip failed");
    return 1;
}

Console.WriteLine($"OpenTimelineIO {OtioObject.NativeVersion}: read {args[0]} ({json.Length} bytes) and {args[1]} ({written.Length} bytes of EDL) and {args[2]} ({projectXml.Length} bytes of FCPXML) on {System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}");
return 0;
