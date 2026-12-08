# FCPXML adapter

`OtioSharp.Adapters.Fcpx` reads and writes Final Cut Pro X FCPXML documents as OtioSharp objects. It is a C# port of the OpenTimelineIO `fcpx_xml` adapter and needs no Python.

```bash
dotnet add package OtioSharp.Adapters.Fcpx --prerelease
```

The snippet assumes `using OtioSharp;` and `using OtioSharp.Adapters.Fcpx;`. It writes a timeline as FCPXML text and reads it back.

```csharp readme:fcpx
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
```

## Entry points

- `Fcpx.ReadString`, `Fcpx.ReadFile` and `Fcpx.ReadStream` return what upstream returns: a `Timeline` for a document with a project, a `SerializableCollection` of timelines for an event or library (the first event only), and a `SerializableCollection` of clips for a document that only holds clips. `Fcpx.AsTimeline` picks the single timeline out of a result.
- `Fcpx.Write` returns FCPXML version 1.8 text for a timeline, or for every timeline in a collection, and does not modify its input. `Fcpx.WriteFile` writes UTF-8 without a byte order mark.
- The read overloads with an `out` list report the elements a drop-mode read skipped.

## What is read and written

Resources (formats, assets and compound clips), the spine with clips, asset clips, gaps and compound clips, connected clips as stacked tracks (lane 1 and up are video tracks, lane -1 and down audio tracks), nested spines with a lane, markers, and the note, keywords and metadata of an event's asset clip, kept under the media reference's `fcpx` metadata.

## Limits and differences from upstream

- Reading refuses what upstream ignores: transitions, filters, titles, retimes and other elements this adapter does not read raise `FcpxUnsupportedException` (`unsupported-element`). Set `FcpxReadOptions.UnsupportedElements` to `Drop` to read as upstream does and get the skipped names back. Roles are not read; role attributes are ignored without an error.
- The XML parser has DTD processing off and no resolver: a DOCTYPE with anything beyond its name raises `FcpxSecurityException`, and entities and XInclude are never processed. Input size (64 MiB), depth (256), element and attribute counts (`MaxAttributes` is 3,000,000, enough for a 64 MiB Final Cut export), distinct names (`MaxDistinctNames`, 10,000), string lengths, the number of objects built, the total work (`MaxWork`) and the characters copied per reference (`MaxCopiedChars`) are bounded by `FcpxReadOptions`.
- Writing is limited by `FcpxWriteOptions.MaxItems`, `MaxNesting`, `MaxStringLength`, `MaxFrames`, `MaxWork` (work units, default 10,000,000, code `work-limit-exceeded`) and `MaxOutputChars` (default 268,435,456, code `output-limit-exceeded`); see [Security notes and limits](Security-notes-and-limits#fcpxml-writing) for the measured cost.
- Media URLs are data and are never opened; the format name is always empty because the upstream `ffprobe` call is not ported.
- Writing refuses what upstream drops or breaks: frame rates without an FCPXML frame duration, effects, transitions, disabled items, other track kinds, other media references and connected clips with no clip underneath. Every value is written through `XmlWriter`; characters XML cannot hold are refused.
- Upstream reads 29.97 and 23.98 content at the integer rates 29 and 23, truncating durations and mixing rates in offsets. The default read keeps that, so a timeline read from such a document cannot be written back.

## Exact NTSC rates

Set `FcpxReadOptions.ExactRates` to read frame rates and times exactly, and `FcpxWriteOptions.ExactRates` to write them back:
```csharp
var read = new FcpxReadOptions { ExactRates = true };
using var timeline = Fcpx.AsTimeline(Fcpx.ReadFile("ntsc.fcpxml", read));
string xml = Fcpx.Write(timeline, new FcpxWriteOptions { ExactRates = true });
```
- A frameDuration of `1001/30000s` gives the rate `30000.0 / 1001` (a `double`, the nearest to the rational); every fraction that reduces to the same rational, such as `2002/60000s`, gives the identical `double`. Times are kept as exact frame counts at that rate, so a 3 frame clip stays 3 frames and neighbouring clips leave no spurious gap. A time that falls between frames is kept as a fractional frame count instead of being truncated. Frame durations and times must be integer rationals (`n/ds` or `ns`); decimals, zero or negative denominators, more than 18 digits and rates outside 1 to `MaxFrameRate` are refused with named codes.
- `RationalTime` equality compares the value rescaled to the other rate with `==`; with identical rate doubles the frame counts compare exactly. Do not compare an exact timeline with one built at `29.97`, which is a different rate.
- A time that falls between frames is kept as a fractional frame count on read, but on write it is approximated as a rational with a bounded denominator, so it can change slightly.
- A drop-frame project loses its drop-frame timecode format on write: `tcFormat` is neither read nor written, as upstream.
- Exact-mode write refuses the decimal rate 23.976 by design, because it is not within 1e-9 of 24000/1001 and is refused with `unsupported-frame-rate`. Use `24000/1001` (23.976023976...), or the legacy value 23.98, which is accepted with or without the option.
- Writing with `ExactRates` accepts the rates 24000/1001, 30000/1001, 60000/1001 and 120000/1001 (within a relative 1e-9) and writes `1001/24000s`, `1001/30000s`, `1001/60000s` and `1001/120000s`; the legacy values 23.98, 29.97 and 59.94 are accepted with or without the option, and any other rate is refused with `unsupported-frame-rate`. Without the option, the exact rates are refused as before.
- The `tcFormat` attribute (DF or NDF) is not read or written, as upstream; FCPXML times are rational seconds, so drop-frame and non-drop-frame documents read to the same frames. Mixed frame rates in one sequence are read with each clip at its own format's rate and compared in seconds; the writer gives each rate its own format.
- Upstream truncates, so no Python comparison exists for this mode; its tests are round trips and fixed frame counts.

## Errors

See [Known differences from the Python adapters](Known-differences-from-the-Python-adapters#fcpxml) for each refusal and [Errors and exception types](Errors-and-exception-types#fcpxml) for the codes.

`FcpxParseException`, `FcpxLimitException`, `FcpxSecurityException` and `FcpxUnsupportedException`, all deriving from `FcpxException`, which carries a stable `Code`.
