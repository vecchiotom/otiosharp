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
- `Cmx3600.Write` returns EDL text for the first track and does not modify the timeline. `Cmx3600.WriteFile` writes UTF-8 without a byte order mark. It checks every limit and refusal first, then renders the text into a temporary file in the destination directory and replaces the destination with it, so a refused or failed write leaves the destination unchanged and no temporary file behind. A symbolic link at the path is replaced, never written through, so its target is not truncated. The new file keeps the mode of the file it replaces without set-user-ID, set-group-ID, sticky or group and other write bits, or is owner-only (0600) when the path was missing or a link. The writer reads the timeline directly and makes no copy unless the style is Premiere or the first track holds a transition, so do not modify the timeline from another thread during the call: the native lock keeps that memory-safe, but the output may mix old and new values or an exception may be raised.

## Options

| Upstream argument | C# option |
| --- | --- |
| `rate` (read) | `Cmx3600ReadOptions.Rate` (default 24) |
| `ignore_timecode_mismatch` | `Cmx3600ReadOptions.IgnoreTimecodeMismatch` |
| (none) | The read limits below: `MaxBytes`, `MaxEvents`, `MaxCommentLines`, `MaxCommentLinesPerEvent`, `MaxMarkers`, `MaxMarkersPerEvent` and `MaxObjects` on `Cmx3600ReadOptions`, and `InvalidBytes` (default `Refuse`) |
| `rate` (write) | `Cmx3600WriteOptions.Rate` (default: the rate of the first track) |
| `style` (`avid`, `nucoda`, `premiere`) | `Cmx3600WriteOptions.Style` |
| `reelname_len` | `Cmx3600WriteOptions.ReelNameLength` (default 8) |
| (none) | `Cmx3600WriteOptions.MaxEvents` (default 1,000,000) and `MaxFallbackChildren` (default 5,000) |

## Limits and differences from upstream

- Reading refuses input over a limit with `EdlParseException`, and `EdlParseException.Limit` names the limit (`EdlLimit`). Files and streams are read with a bounded buffer, and lines are read one at a time, so a limit that trips stops the read before the rest of the input is touched.
- Writing refuses a track with more than `Cmx3600WriteOptions.MaxEvents` children with `EdlNotSupportedException`. A track is written in linear time when its clips and gaps use at most 16 distinct rates, mixed rates included. A track with more distinct rates needs one walk over the track per event, so it is refused above `MaxFallbackChildren` children (default 5,000, about 2.5 s of work in the worst case).
- Writing refuses line breaks and control characters in any value. Tabs are allowed, except in reel names.
- Writing refuses tracks that contain nested compositions, or a transition next to one. The upstream adapter silently drops such children; this port raises `EdlNotSupportedException`.

### Read limits

Every limit applies at the default options and can be raised for trusted input. A multi-track channel code such as `AA/V` copies the clip, its markers, comments and transition to every track, and the two events of a `SPLIT` share one block of comments, so the copies count against the limits as well.

| Option | Default | `EdlLimit` | What it bounds |
| --- | --- | --- | --- |
| `MaxBytes` | 64 MiB | `MaxBytes` | Input size in bytes of UTF-8. |
| `MaxEvents` | 1,000,000 | `MaxEvents` | Event lines. |
| (fixed) | 8,192 characters | `MaxLineLength` | The length of one line. |
| `MaxCommentLines` | 1,000,000 | `MaxCommentLines` | Comment lines in the whole EDL, locator lines included. |
| `MaxCommentLinesPerEvent` | 100,000 | `MaxCommentLinesPerEvent` | Comment lines of one event, or of one `SPLIT` pair. |
| `MaxMarkersPerEvent` | 10,000 | `MaxMarkersPerEvent` | Locator (`LOC`) lines of one event, or of one `SPLIT` pair. |
| `MaxMarkers` | 250,000 | `MaxMarkers` | Markers created in total, copies for every track and every `SPLIT` event included. |
| `MaxObjects` | 2,000,000 | `MaxObjects` | Work budget: every native object (clip, media reference, gap, transition, track, marker, effect), every metadata dictionary and every metadata entry created, copies included. A name, URL or comment of more than 255 characters counts one more unit per 256 characters. |

The cost depends on the event. A bare event (reel `AX`, no comments) costs about 3 units. An event with a reel and one source comment costs about 10, so the default budget fits about 200,000 single-track events or about 66,000 `AA/V` events. A 5,000-event feature EDL costs about 50,000 units with single-channel cuts and about 330,000 with `AA/V`, CDL and notes on every event, which is about 6 times under the default. Raise `MaxObjects` (and `MaxEvents`) for a larger list.

At the defaults the work is bounded whatever the input, because the budget is spent before the objects are created. Measured with 64 MiB inputs on Linux x64, in one process that also holds the input text (about 190 MB): `AA/V` events refused after 9.6 s at 951 MB peak, `AA/V` events with dissolves 8.1 s at 767 MB, and the heaviest accepted shape (a `SPLIT` pair followed by 8,000-character comment lines, 1.58 million units) read in 6.2 s at 1.27 GB peak. Plan for about 1.3 GB above the input for the worst accepted input; lower `MaxObjects` to shrink that.

## Errors

- `EdlParseException`: malformed or inconsistent EDL text.
- `EdlTimecodeException`: a timecode or frame number is invalid at the rate in use.
- `EdlNotSupportedException`: the timeline or options cannot be written as an EDL.

All derive from `EdlException`. Unreadable structure is refused, with these exceptions that the upstream adapter shares: record timecode is repaired when `IgnoreTimecodeMismatch` is set; a `LOC` line that does not carry a timecode, and a comment line that holds only `*` characters, are dropped; a repeated `FROM CLIP NAME`, `TO CLIP NAME`, `FROM CLIP`, `ASC_SOP`, `ASC_SAT` or `M2` comment keeps the last value; and an unpaired surrogate or invalid byte is refused (see below).

Text that is not valid is refused: a file or stream with bytes that are not valid UTF-8 (or UTF-16 or UTF-32 when a byte order mark selects it), or a string with an unpaired surrogate, throws `EdlParseException` with `EdlLimit.InvalidText`, because replacing the bytes could merge distinct reel or clip names. Upstream OpenTimelineIO 0.18.1 reads the file with `open(filepath, encoding="utf-8")`: it decodes strictly too, but does not handle a byte order mark. A UTF-8 byte order mark makes its first line fail with "Unknown event type", and a UTF-16 or UTF-32 file raises `UnicodeDecodeError`. This port skips a UTF-8 byte order mark and reads UTF-16 and UTF-32 files that start with one. Set `Cmx3600ReadOptions.InvalidBytes` to `EdlInvalidBytes.Replace` to read such a file with U+FFFD in place of each invalid sequence.

Differences from upstream are collected in [Known differences from the Python adapters](Known-differences-from-the-Python-adapters#edl-cmx-3600). Every exception is listed in [Errors and exception types](Errors-and-exception-types#edl).

See the [API reference](API-OtioSharp.Adapters.Cmx3600) for every type.
