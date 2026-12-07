using OtioSharp;
using OtioSharp.Adapters.Cmx3600;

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

Console.WriteLine($"OpenTimelineIO {OtioObject.NativeVersion}: read {args[0]} ({json.Length} bytes) and {args[1]} ({written.Length} bytes of EDL) on {System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}");
return 0;
