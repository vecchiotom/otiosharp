# Security notes and limits

## Untrusted `.otio` input

`OtioObject.ReadFile`, `ReadString` and `ReadStream` read the content once, check its size and nesting depth against `OtioReadOptions`, and parse that same content. The defaults are 256 nesting levels and 64 MiB. Change them by passing your own `OtioReadOptions` to a call (`OtioReadOptions.Default` is immutable; use `OtioReadOptions.Default with { MaxDepth = 64 }` to derive one); `MaxDepth` accepts 1 to 1024 and `MaxBytes` accepts 1 to `Int32.MaxValue`.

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

- The native parser has its own guard and refuses text nested deeper than 1024 levels.
- Objects built through the API are checked for cycles on insert. A very deep tree built in code can still exhaust the native stack when cloned or serialized.
- A file that cannot be opened fails closed with an `OtioException` whose `Code` is `OtioReadOptions.FileOpenFailedCode`.

## FCPXML input

`OtioSharp.Adapters.Fcpx` treats FCPXML as hostile. DTD processing is off and no resolver is set, so entities, external DTDs and XInclude are never processed; a DOCTYPE with anything beyond its name is refused with `FcpxSecurityException`. `FcpxReadOptions` bounds the input size, element depth, element and attribute counts, string lengths, the number of objects built, the total work (`MaxWork`) and the characters copied for every reference to a shared value (`MaxCopiedChars`), and stream reads stop at the limit. Time values are parsed by hand with checked ranges. Media URLs inside a document are data and are never opened. See [FCPXML adapter](FCPXML-adapter).

### FCPXML writing

`Fcpx.Write` costs time in proportion to the number of items it writes, plus the nesting of compound clips: an item inside a compound clip is written again at every level above it, up to `MaxNesting` (64), so its names and URLs are written again each time. Two options bound that cost.

- `FcpxWriteOptions.MaxOutputChars` (default 67,108,864 characters, 64 Mi, code `output-limit-exceeded`) bounds the document. An early estimate counts every element name, attribute and text, with the markup around them, as the tree is built, once per time it is written, so a runaway timeline is refused before the document is serialized. The final authority is a counting writer under the XML serializer, which counts the characters actually written (entities such as `&amp;`, `&lt;`, `&quot;` and `&#x9;`, indentation and the declaration included) and stops the moment the limit is passed. Measured peaks: a 50-million-character write peaks at about 400 MB through `Fcpx.Write`, which returns the text, and about 200 MB through `Fcpx.WriteFile`, which streams through the counting writer to a temporary file and moves it into place (a refused write leaves no file). `Fcpx.WriteFile` replaces the destination rather than writing through it: a symbolic link at the path is replaced by the new file, the new file keeps the permissions of the file it replaces without the set-user-ID, set-group-ID and sticky bits and without group or other write permission (so at most 0755), and is owner-only (0600) when there was no file or the path is a symbolic link (on Windows it inherits the directory's), and the temporary file has a short random name in the same directory, so long destination names are not a problem. A write that is refused for escaped content (six clips with 1,000,000 double quotes in their names at nesting depth 40) stops after 0.14 s and 130 MB of allocation.
- `FcpxWriteOptions.MaxWork` (default 10,000,000, code `work-limit-exceeded`) counts written items, descendants visited, parent-chain steps, the size of every stack whose duration is computed, one unit per 64 characters written, and one unit per hundred children for each range it must ask the native library for (see below).

A track is written in one pass whatever its source range or its mix of up to 16 frame rates: the writer adds up the children's durations once and reads each child's offset from the running sum, using the same arithmetic as the native library. Two cases fall back to one native range lookup per item, which costs time in proportion to the item's position in the track: a track with more than 16 distinct frame rates, and an item whose position against its track's source range lies within a relative 1e-9 of a boundary without being exactly on it, where the writer lets the native library decide so that both always agree on whether the item can be written. A hostile document can force every item into the fallback; `MaxWork` bounds that to about 31,000 items (about 3.3 s of CPU at the defaults), and a timeline that needs more must raise `MaxWork`. The one-pass offsets are checked against the native library in tests to a relative 1e-12, not bit for bit. When a track with a source range holds children of very different sign and size (for example +1e11 frames followed by -1e11), partial sums cancel and an offset can be inexact in its last digits; the writer does not refuse negative durations, and the effect is on the accuracy of the written offsets only.

Measured on one core of a loaded machine, at default options: 990,000 gaps in one track write in 8 to 16 s (7.6 million work units, 44 million characters); 32 nested compound clips of 300 gaps each write in about 9 s (8.0 million units). `MaxItems`, `MaxWork` and `MaxOutputChars` together bound what a hostile timeline can cost. The 64 Mi `MaxOutputChars` default means a timeline of 1,000,000 items, which `MaxItems` allows, cannot be written at the defaults (990,000 gaps already produce 44 million characters, and clips with names and URLs produce more): raise `MaxOutputChars` and `MaxWork` explicitly for such a document.

A service that converts FCPXML or timelines from untrusted users should lower `FcpxReadOptions.MaxObjects` and `MaxWork`, and `FcpxWriteOptions.MaxItems`, `MaxWork` and `MaxOutputChars`, to what its largest legitimate document needs. The defaults suit a desktop tool, not a shared service: a 5 KB document of nested ref-clips can reach the 1,000,000-object read limit with a peak near 390 MB.

## File bundles

`OtioSharp.Bundles` reads archives that may be hostile.

- Entry names are checked before anything is read or written: absolute paths, `..` segments, drive letters, alternate data streams, backslashes, control and formatting characters, reserved Windows names and names that differ only by case or Unicode normalization are refused with `BundleUnsafePathException` or `BundleFormatException`.
- Symbolic links and special files in an archive are refused with `BundleLinkException`. When writing, a media file that is itself a link is always refused, and a linked parent directory is refused only when `MediaRoots` is set; with `AllowAnyLocalFile` and no roots it is followed, so use `MediaRoots` for untrusted timelines.
- `BundleLimits` (immutable; `BundleLimits.Default` is shared and read only) caps the entry count (100,000), the size of one entry (64 GiB), the total (256 GiB) and the compression ratio (100 per entry from 256 bytes up, and for the whole archive from 1 MiB up, checked again while extracting). The central directory is checked against the entry limit before it is parsed, zip64 included. Declared sizes and checksums are verified while reading, so a header that lies is refused.
- `content.otio` is read with `OtioReadOptions`, so the size and depth limits of the core apply.
- Writes and extractions go through a temporary name beside the destination and are moved into place; an existing destination is never overwritten unless `BundleWriteOptions.Overwrite` is set for an `.otioz` file.
- `BundleWriteOptions.MediaRoots` confines which local files may be copied into a bundle and must be set for untrusted timelines; without it a write refuses unless `AllowAnyLocalFile` is set.

## Native library location

`OTIOSHARP_NATIVE_DIR` makes OtioSharp load the native library from the directory it names. Treat it like any other library search path and do not let untrusted users set it.

## Native binary hardening

Native binaries are built with stack protector, `_FORTIFY_SOURCE`, full RELRO and a non-executable stack on Linux, and with control-flow guard, CET compatibility and ASLR on Windows. Exported symbols are restricted to the `otio_` prefix.

## Threading

The OpenTimelineIO object graph is not thread-safe. See [Reading and writing](Reading-and-writing#behavior-notes).
