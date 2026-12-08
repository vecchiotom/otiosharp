# Reading and writing

Every snippet on this page is compiled and run as a test in `samples/Examples`, and a test fails when the page drifts from that source. The snippets assume `using OtioSharp;`.

## Read

`OtioObject.ReadFile`, `OtioObject.ReadString` and `OtioObject.ReadStream` return the root object as its typed wrapper, for example a `Timeline`. Wrappers hold a native reference, so dispose them with `using`.

```csharp readme:read-file
using var timeline = (Timeline)OtioObject.ReadFile("simple_cut.otio");
Console.WriteLine($"{timeline.Name}: {timeline.Duration.ToSeconds()} s");
```

## Walk a timeline

A `Timeline` holds a `Stack` of tracks in `Tracks`. Each `Track` holds clips, gaps and transitions in `Children`. `RangeOfChildAtIndex` returns the range a child covers inside its track.

```csharp readme:walk-timeline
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
```

## Build and write

Create the objects, add them to their parents' `Children`, and serialize with `ToJson`.

```csharp readme:build-and-write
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
```

`ToJson(int indent = 4)` clamps the indent to 0..32. `Clone` makes a deep copy and `IsEquivalentTo` compares two objects structurally.

## Limits on read

Reads are bounded by `OtioReadOptions`: 256 nesting levels and 64 MiB by default, plus 200,000 OTIO objects, 3,000,000 JSON values, 33,554,432 units of parse work and 64 levels of object nesting (see [Security notes and limits](Security-notes-and-limits)). Pass your own options per call. `OtioReadOptions.Default` is an immutable shared instance; derive a variant with `OtioReadOptions.Default with { MaxDepth = 64 }`. A refused document raises an `OtioException` whose `Code` is `OtioReadOptions.NestingTooDeepCode`, `OtioReadOptions.DocumentTooLargeCode`, `OtioReadOptions.TooManyObjectsCode`, `OtioReadOptions.ObjectsTooDeepCode`, `OtioReadOptions.TooManyValuesCode` or `OtioReadOptions.TooMuchWorkCode` or `OtioReadOptions.ObjectReferencesCode`; a file that cannot be opened raises `OtioReadOptions.FileOpenFailedCode`.

```csharp readme:read-limits
var limits = new OtioReadOptions { MaxDepth = 64, MaxBytes = 16 };
try
{
    using var untrusted = OtioObject.ReadFile("simple_cut.otio", limits);
}
catch (OtioException error) when (error.Code == OtioReadOptions.DocumentTooLargeCode)
{
    Console.WriteLine($"refused: code {error.Code}");
}
```

## Behavior notes

- Time values: `RationalTime` and `TimeRange` compare like opentime. Values are rescaled across rates, and ranges compare within 1/384000 s.
- Metadata: dictionaries are read and written whole as JSON on each access, so each write is a read-modify-write, and every `Count`, indexer or `TryGetValue` call re-reads the whole dictionary; read it once into a local dictionary when you need many keys. Values that are OpenTimelineIO objects cannot be stored. The strings `@@otio-nan`, `@@otio-inf` and `@@otio-ninf` are reserved.
- Threading: the object graph is not thread-safe. The native shim serializes every entry point with one process-wide lock, so independent objects are safe to use concurrently, but a graph shared between threads needs your own synchronization.
