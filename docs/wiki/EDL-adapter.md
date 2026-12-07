# EDL adapter

`OtioSharp.Adapters.Cmx3600` reads and writes CMX 3600 edit decision lists as OtioSharp timelines. It is a C# port of the OpenTimelineIO `cmx_3600` adapter and needs no Python.

```bash
dotnet add package OtioSharp.Adapters.Cmx3600 --prerelease
```

The snippet assumes `using OtioSharp;` and `using OtioSharp.Adapters.Cmx3600;`. It writes the first track of a timeline as EDL text and reads it back. Every clip written must have a source range; a clip without one raises `EdlNotSupportedException`.

```csharp readme:edl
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
```

## Entry points

- `Cmx3600.ReadString`, `Cmx3600.ReadFile`, `Cmx3600.ReadStream` (decoded as UTF-8) and `Cmx3600.Read` (from a `TextReader`) return a `Timeline`.
- `Cmx3600.Write` returns EDL text for the first track and does not modify the timeline. `Cmx3600.WriteFile` writes UTF-8 without a byte order mark.

## Options

| Upstream argument | C# option |
| --- | --- |
| `rate` (read) | `Cmx3600ReadOptions.Rate` (default 24) |
| `ignore_timecode_mismatch` | `Cmx3600ReadOptions.IgnoreTimecodeMismatch` |
| (none) | `Cmx3600ReadOptions.MaxBytes` (default 64 MiB) and `Cmx3600ReadOptions.MaxEvents` (default 1,000,000) |
| `rate` (write) | `Cmx3600WriteOptions.Rate` (default: the rate of the first track) |
| `style` (`avid`, `nucoda`, `premiere`) | `Cmx3600WriteOptions.Style` |
| `reelname_len` | `Cmx3600WriteOptions.ReelNameLength` (default 8) |

## Limits and differences from upstream

- Reading refuses input over `MaxBytes` and more than `MaxEvents` events with `EdlParseException`. Files and streams are read with a bounded buffer.
- Writing refuses line breaks and control characters in any value. Tabs are allowed, except in reel names.
- Writing refuses tracks that contain nested compositions, or a transition next to one. The upstream adapter silently drops such children; this port raises `EdlNotSupportedException`.

## Errors

- `EdlParseException`: malformed or inconsistent EDL text.
- `EdlTimecodeException`: a timecode or frame number is invalid at the rate in use.
- `EdlNotSupportedException`: the timeline or options cannot be written as an EDL.

All derive from `EdlException`. Nothing is skipped or repaired silently, except when `IgnoreTimecodeMismatch` is set.

Differences from upstream are collected in [Known differences from the Python adapters](Known-differences-from-the-Python-adapters#edl-cmx-3600). Every exception is listed in [Errors and exception types](Errors-and-exception-types#edl).

See the [API reference](API-OtioSharp.Adapters.Cmx3600) for every type.
