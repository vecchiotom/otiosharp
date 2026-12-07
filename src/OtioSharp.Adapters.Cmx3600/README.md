# OtioSharp.Adapters.Cmx3600

A CMX 3600 EDL adapter for [OtioSharp](https://github.com/vecchiotom/otiosharp): a function-by-function
C# port of the OpenTimelineIO `cmx_3600` adapter. It reads EDL text into an OtioSharp `Timeline` and
writes a timeline back to EDL text, with no Python and no extra native install.

    dotnet add package OtioSharp.Adapters.Cmx3600 --prerelease

```csharp
using OtioSharp.Adapters.Cmx3600;

var timeline = Cmx3600.ReadFile("cut.edl", new Cmx3600ReadOptions { Rate = 25 });
string edl = Cmx3600.Write(timeline, new Cmx3600WriteOptions { Style = Cmx3600Style.Nucoda });
```

## Options

| Upstream argument | C# option |
| --- | --- |
| `rate` (read) | `Cmx3600ReadOptions.Rate` (default 24) |
| `ignore_timecode_mismatch` | `Cmx3600ReadOptions.IgnoreTimecodeMismatch` |
| `rate` (write) | `Cmx3600WriteOptions.Rate` (default: the rate of the first track) |
| `style` (`avid`, `nucoda`, `premiere`) | `Cmx3600WriteOptions.Style`; `Cmx3600Styles.Parse` maps the names |
| `reelname_len` | `Cmx3600WriteOptions.ReelNameLength` (default 8, null or 0 keeps full names) |

## Coverage

Read and write of cuts, dissolves and wipes (wipes read only), speed effects (`M2` lines to
`LinearTimeWarp` and `FreezeFrame`), locators as markers, reel names, `FROM CLIP NAME`, `TO CLIP NAME`,
`FROM CLIP`, `FROM FILE`, image sequences, `ASC_SOP` and `ASC_SAT` as `cdl` metadata, black and bars
generators, multi-track channel shorthands, and NTSC drop-frame timecode (`;` separators at 29.97 and
59.94, handled by the OpenTimelineIO core).

## Errors

- `EdlParseException`: malformed or inconsistent EDL text.
- `EdlTimecodeException`: a timecode or frame number is invalid at the rate in use.
- `EdlNotSupportedException`: the timeline or options cannot be written as an EDL.

All derive from `EdlException`. Nothing is skipped or repaired silently, except when
`IgnoreTimecodeMismatch` is set, which is the documented repair mode.

## Limits and differences from upstream

- Reading refuses input over `Cmx3600ReadOptions.MaxBytes` (default 64 MiB) and more than
  `MaxEvents` events (default 1,000,000), with `EdlParseException`. Files and streams are read with a
  bounded buffer.
- Writing refuses line breaks and control characters in any value (tabs are allowed except in reel
  names), and refuses tracks that contain nested compositions or a transition next to one. The
  upstream adapter silently drops such children; this port raises `EdlNotSupportedException`.

## Parity

The behavior is checked against the Python adapter run as an oracle, never at run time. See
`tests/Parity/README.md` in the repository.

## License

Apache-2.0. The adapter logic is derived from the OpenTimelineIO cmx_3600 adapter, Copyright
Contributors to the OpenTimelineIO project, also Apache-2.0.
