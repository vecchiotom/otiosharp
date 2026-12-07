# OtioSharp.Adapters.Fcpx

A Final Cut Pro X (FCPXML) adapter for [OtioSharp](https://github.com/vecchiotom/otiosharp): a
function-by-function C# port of the OpenTimelineIO `fcpx_xml` adapter. It reads FCPXML into OtioSharp
objects and writes a timeline back to FCPXML, with no Python and no extra native install.

    dotnet add package OtioSharp.Adapters.Fcpx --prerelease

```csharp
using OtioSharp.Adapters.Fcpx;

var root = Fcpx.ReadFile("project.fcpxml");
Timeline timeline = Fcpx.AsTimeline(root);
string xml = Fcpx.Write(timeline);
```

## Entry points

- `Fcpx.ReadString`, `Fcpx.ReadFile` and `Fcpx.ReadStream` return the same shape as upstream: a
  `Timeline` for a document with a `project`, a `SerializableCollection` of timelines for an `event` or
  `library` (the first event only, as upstream), and a `SerializableCollection` of clips and compound
  clips for a document that only holds clips. `Fcpx.AsTimeline` picks the single timeline out of a result.
- `Fcpx.Write` returns FCPXML version 1.8 text for a `Timeline`, or for every timeline in a
  `SerializableCollection`, and does not modify its input. `Fcpx.WriteFile` writes UTF-8 without a byte
  order mark.
- The read overloads with an `out IReadOnlyList<FcpxDroppedElement>` parameter report what a drop-mode
  read skipped.

## What is read and written

Resources (formats, assets, media), the spine with its clips, asset clips, gaps and compound clips
(`ref-clip`), connected clips as stacked tracks (lane 1 and up are video tracks, lane -1 and down audio
tracks), nested spines with a lane, markers (`completed` 0 and 1 map to RED and GREEN, a missing value
to PURPLE), and the `note`, `keyword` and `md` metadata of an event's `asset-clip` under the media
reference's `fcpx` metadata, as upstream does.

## Options

| Upstream | C# |
| --- | --- |
| (none; the adapter takes no arguments) | `FcpxReadOptions.UnsupportedElements` (`Refuse` by default, or `Drop`) |
| (none) | `FcpxReadOptions` limits: `MaxBytes` (64 MiB), `MaxDepth` (256), `MaxElements`, `MaxAttributes`, `MaxDistinctNames`, `MaxAttributesPerElement`, `MaxAttributeLength`, `MaxTextLength`, `MaxNameLength`, `MaxObjects`, `MaxWork`, `MaxCopiedChars`, `MaxCompoundDepth`, `MaxFrames`, `MaxFrameRate` |
| event name from today's date | `FcpxWriteOptions.DefaultEventName` |
| (none) | `FcpxWriteOptions` limits: `MaxItems`, `MaxNesting`, `MaxStringLength`, `MaxFrames` |

Options are immutable records; `Default` is a shared read-only instance.

Known limitation: like upstream, 29.97 and 23.98 content is read at the integer rates 29 and 23, so exact NTSC rates are not preserved and such a timeline cannot be written back; a follow-up will address it.

## Errors

All derive from `FcpxException`, which has a stable `Code`.

- `FcpxParseException`: malformed XML, missing resources or attributes, invalid numbers.
- `FcpxLimitException`: a configured limit was exceeded.
- `FcpxSecurityException`: a DOCTYPE with an internal subset or external identifier (`dtd-refused`).
- `FcpxUnsupportedException`: an element or timeline construct this adapter does not model.

## Security

The input is treated as hostile. XML is parsed with DTD processing off and no resolver, so entities,
external DTDs and XInclude are never processed, and a DOCTYPE with anything beyond its name is refused.
Input size, depth, element and attribute counts and string lengths are bounded before they are spent, and total work and copied characters (counted again for every reference to a shared value) are bounded by `MaxWork` and `MaxCopiedChars`.
Time values are parsed by hand with bounded digits and checked ranges. Media URLs are data: they are
never opened or resolved, and the upstream `ffprobe` call is not ported. On write, every value goes
through `XmlWriter`, and characters XML cannot hold and unsafe attribute names are refused.

## Differences from upstream

The reference is `otio-fcpx-xml-adapter` 1.0.0 (commit `09e76ab1505805563e1210c6f265325b9a2ce242`)
with OpenTimelineIO 0.18.1. Upstream behaviors that are kept on purpose, so that both adapters agree:
frame rates are the integer part of the frame duration (29.97 reads as 29), connected-clip lanes are
sorted as text, a clip without usable media is written with the URL `file:///tmp/<name>`, markers are copied to every `video`/`audio` child of a clip, and marker colors other
than RED and GREEN are written as plain markers. Differences:

- Upstream ignores every element it does not read (transitions, filters, titles, retimes with
  `timeMap`, collections and so on). This port refuses them with `unsupported-element`; set
  `UnsupportedElements` to `Drop` to read as upstream does and get the skipped names back. Attributes
  that upstream does not read, such as roles, are ignored, and roles are not modeled.
- A document with nothing to read returns `None` upstream; this port throws `no-timeline-content`.
- Upstream failures that surface as Python errors (`AttributeError`, `TypeError`, `ValueError`,
  `ZeroDivisionError`, `UnboundLocalError`) are named `FcpxParseException` codes.
- Numbers use a strict decimal grammar (no `inf`, `nan`, hex or underscores) and a frame duration that
  gives a rate below 1 is refused.
- Names containing an apostrophe are written; upstream fails on them.
- Writing refuses what upstream drops or breaks: frame rates without a frame duration (upstream writes
  an empty `frameDuration`, which also means a timeline read at 29.97 cannot be written back), effects,
  transitions, disabled items, tracks that are neither Video nor Audio, media references other than
  external and missing ones, and connected clips with no clip underneath.
- The format name is always empty: upstream fills it from `ffprobe` when the media file exists on disk,
  which this port never does.
- The root element must be `fcpxml` in no namespace, the encoding must be UTF-8 or UTF-16, and a
  DOCTYPE must be the plain `<!DOCTYPE fcpxml>` that Final Cut Pro writes.
