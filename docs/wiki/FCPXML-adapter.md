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

- Reading refuses what upstream ignores: transitions, filters, titles, retimes and other elements this adapter does not read raise `FcpxUnsupportedException` (`unsupported-element`). Set `FcpxReadOptions.UnsupportedElements` to `Drop` to read as upstream does and get the skipped names back. Roles are not modeled.
- The XML parser has DTD processing off and no resolver: a DOCTYPE with anything beyond its name raises `FcpxSecurityException`, and entities and XInclude are never processed. Input size (64 MiB), depth (256), element and attribute counts, string lengths, the number of objects built, the total work (`MaxWork`) and the characters copied per reference (`MaxCopiedChars`) are bounded by `FcpxReadOptions`.
- Media URLs are data and are never opened; the format name is always empty because the upstream `ffprobe` call is not ported.
- Writing refuses what upstream drops or breaks: frame rates without an FCPXML frame duration, effects, transitions, disabled items, other track kinds, other media references and connected clips with no clip underneath. Every value is written through `XmlWriter`; characters XML cannot hold are refused.
- Upstream reads 29.97 and 23.98 content at the integer rates 29 and 23. The port keeps that, so a timeline read from such a document cannot be written back.

## Errors

`FcpxParseException`, `FcpxLimitException`, `FcpxSecurityException` and `FcpxUnsupportedException`, all deriving from `FcpxException`, which carries a stable `Code`.
