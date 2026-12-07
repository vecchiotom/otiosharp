using OtioSharp;

if (args.Length != 1)
{
    Console.Error.WriteLine("usage: Consumer <file.otio>");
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

Console.WriteLine($"OpenTimelineIO {OtioObject.NativeVersion}: read {args[0]} ({json.Length} bytes) on {System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}");
return 0;
