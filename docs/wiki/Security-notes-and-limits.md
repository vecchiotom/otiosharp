# Security notes and limits

## Untrusted `.otio` input

`OtioObject.ReadFile`, `ReadString` and `ReadStream` read the content once, check it against `OtioReadOptions` in one linear pass that allocates nothing proportional to the input, and parse that same content. The native parser costs far more than the file size suggests: about 0.7 to 2.1 KiB per counted OTIO object, up to about 230 bytes per JSON value, and CPU that grows with nesting because it copies each finished subtree into its parent at every level. Only the size limit would therefore leave several GiB and many minutes reachable, so the options bound the work as well:

| Option | Default | Refused with | Bounds |
| --- | --- | --- | --- |
| `MaxBytes` | 64 MiB | code 8 | the input size (1 to `Int32.MaxValue`) |
| `MaxDepth` | 256 | code 7 | JSON nesting (1 to 1024) |
| `MaxObjects` | 200,000 | code 9 | objects carrying an `OTIO_SCHEMA` key, at any depth, not counting the exact value schemas `RationalTime.1`, `TimeRange.1`, `TimeTransform.1`, `Color.1`, `V2d.1` and `Box2d.1` (any other name or version counts); a clip with a source range and a media reference counts as two |
| `MaxObjectDepth` | 64 | code 10 | OTIO objects nested inside one another, counted apart from JSON nesting (1 to 64); real timelines nest about 5 to 10 levels |
| `MaxValues` | 3,000,000 | code 11 | every JSON value, at any depth |
| `MaxWork` | 33,554,432 | code 12 | the sum over every JSON value of its nesting depth, plus the nesting depth for every 64 bytes of each string or key |

Object references (an `OTIO_REF_ID` key, and so the `SerializableObjectRef` schema) are refused with code 13 whatever the limits: this library never writes them, and a reference lets a few hundred bytes describe a cycle (which crashes a tree walk) or a shared subtree that expands exponentially.

Measured on Linux x64 at the defaults, per worst shape: 3,000,000 keys 650 MiB and 2.7 s; 200,000 `Clip.1` objects at the limit 450 MiB and 1.5 s; objects and values both at their limits about 1.1 GiB and 3.5 s; nested dictionaries at the work limit about 5 to 8 s; one 60 MB string at depth 8 about 1.3 s. The native lock is held for the whole parse, so every other OTIO call in the process waits. A 50,000-clip track with source ranges and media references (37.3 MB compact) reads in about 1.6 seconds and 260 MiB; the largest genuine timeline the defaults read is about 41,700 clips indented or 70,000 compact. The managed copies of a 64 MiB input add about 256 MiB. Raise the limits per call for larger trusted files. `OtioReadOptions.Default` is immutable; use `OtioReadOptions.Default with { MaxObjects = 1_000_000 }` to derive a variant.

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

- The native parser applies the same checks to every text it parses, including metadata set through the API (with the default limits), and refuses text nested deeper than 1024 levels.
- Objects built through the API are checked for cycles on insert. Writing, cloning, downgrading, comparing and searching a tree nested deeper than 64 object levels is refused with code 7 (comparison returns `false`). The write-side cap follows compositions, collections, timelines, effects, markers and media references; objects nested inside metadata dictionaries sit outside it and are bounded by the read limits that apply when the metadata is set. What the stack proof covers is a 64-level object tree on a default 1 MiB Windows stack; deeply nested metadata containers inside such a tree are not stack-tested in combination with it. The native core recurses once per level on those calls, so the cap is proven on a default 1 MiB Windows stack: the win-x64 CI job builds a tree of exactly 64 levels and runs every operation on a plain thread-pool thread. Deeper work would need a bigger stack, which is why the cap is not configurable above 64. A tree that visits more than 1,000,000 nodes (300,000 when comparing) is refused with code 9, so a shared child inserted many times cannot expand without bound; a genuine timeline has one visit per clip, media reference, effect or marker (about 150,000 for 50,000 clips). Releasing a very deep tree is not guarded.
- A native file read refuses anything that is not a regular file (a pipe, a device, a directory) with code 14, and opens files without blocking.
- A file that cannot be opened fails closed with an `OtioException` whose `Code` is `OtioReadOptions.FileOpenFailedCode`.
- `WriteTo` and `WriteFile` check the write limits above before the first byte leaves the native library, so a refused document hands nothing to the stream and `WriteFile` leaves its destination untouched. The native serializer then pushes the JSON through a callback in chunks of at most 64 KiB; no exception crosses the native frames. The callback catches every exception from the stream, tells the native side to stop, and `WriteTo` rethrows the same exception after the native call returns. `WriteFile` writes a temporary file in the destination folder in binary mode (no newline translation on Windows), flushes it and moves it over the destination only after the whole document was written, so a full disk or any other failure removes the temporary file and keeps the old content. `WriteTo` cannot take bytes back: when the stream or the core fails part way, the bytes already written stay in the stream.
- The streaming serializer is a small addition to the core's `serialization.cpp` (`native/otio_c/patches/serialization_sink.inc`). The build includes the unmodified submodule file from a generated translation unit and refuses to configure when that file's SHA-256 differs from the pinned value, so a submodule update forces a review of the addition.

## FCPXML input

`OtioSharp.Adapters.Fcpx` treats FCPXML as hostile. DTD processing is off and no resolver is set, so entities, external DTDs and XInclude are never processed; a DOCTYPE with anything beyond its name is refused with `FcpxSecurityException`. `FcpxReadOptions` bounds the input size, element depth, element and attribute counts, string lengths, the number of objects built, the total work (`MaxWork`) and the characters copied for every reference to a shared value (`MaxCopiedChars`), and stream reads stop at the limit. Time values are parsed by hand with checked ranges. Media URLs inside a document are data and are never opened. See [FCPXML adapter](FCPXML-adapter).

### FCPXML writing

`Fcpx.Write` costs time in proportion to the number of items it writes, plus the nesting of compound clips: an item inside a compound clip is written again at every level above it, up to `MaxNesting` (64), so its names and URLs are written again each time. Two options bound that cost.

- `FcpxWriteOptions.MaxOutputChars` (default 67,108,864 characters, 64 Mi, code `output-limit-exceeded`) bounds the document. An early estimate counts every element name, attribute and text, with the markup around them, as the tree is built, once per time it is written, so a runaway timeline is refused before the document is serialized. The final authority is a counting writer under the XML serializer, which counts the characters actually written (entities such as `&amp;`, `&lt;`, `&quot;` and `&#x9;`, indentation and the declaration included) and stops the moment the limit is passed. Measured peaks: a 50-million-character write peaks at about 400 MB through `Fcpx.Write`, which returns the text, and about 200 MB through `Fcpx.WriteFile`, which streams through the counting writer to a temporary file and moves it into place (a refused write leaves no file). `Fcpx.WriteFile` replaces the destination rather than writing through it: a symbolic link at the path is replaced by the new file, the new file keeps the permissions of the file it replaces without the set-user-ID, set-group-ID and sticky bits and without group or other write permission (so at most 0755), and is owner-only (0600) when there was no file or the path is a symbolic link (on Windows it inherits the directory's), and the temporary file has a short random name in the same directory, so long destination names are not a problem. A write that is refused for escaped content (six clips with 1,000,000 double quotes in their names at nesting depth 40) stops after 0.14 s and 130 MB of allocation.
- `FcpxWriteOptions.MaxWork` (default 10,000,000, code `work-limit-exceeded`) counts written items, descendants visited, parent-chain steps, the size of every stack whose duration is computed, one unit per 64 characters written, and one unit per hundred children for each range it must ask the native library for (see below).

A track is written in one pass whatever its source range or its mix of up to 16 frame rates: the writer adds up the children's durations once and reads each child's offset from the running sum, using the same arithmetic as the native library. Two cases fall back to one native range lookup per item, which costs time in proportion to the item's position in the track: a track with more than 16 distinct frame rates, and an item whose position against its track's source range lies within a relative 1e-9 of a boundary without being exactly on it, where the writer lets the native library decide so that both always agree on whether the item can be written. A hostile document can force every item into the fallback; `MaxWork` bounds that to about 31,000 items (about 3.3 s of CPU at the defaults), and a timeline that needs more must raise `MaxWork`. The one-pass offsets are checked against the native library in tests to a relative 1e-12, not bit for bit. When a track with a source range holds children of very different sign and size (for example +1e11 frames followed by -1e11), partial sums cancel and an offset can be inexact in its last digits; the writer does not refuse negative durations, and the effect is on the accuracy of the written offsets only.

Measured on one core of a loaded machine, at default options: 990,000 gaps in one track write in 8 to 16 s (7.6 million work units, 44 million characters); 32 nested compound clips of 300 gaps each write in about 9 s (8.0 million units). `MaxItems`, `MaxWork` and `MaxOutputChars` together bound what a hostile timeline can cost. The 64 Mi `MaxOutputChars` default means a timeline of 1,000,000 items, which `MaxItems` allows, cannot be written at the defaults (990,000 gaps already produce 44 million characters, and clips with names and URLs produce more): raise `MaxOutputChars` and `MaxWork` explicitly for such a document.

A service that converts FCPXML or timelines from untrusted users should lower `FcpxReadOptions.MaxObjects` and `MaxWork`, and `FcpxWriteOptions.MaxItems`, `MaxWork` and `MaxOutputChars`, to what its largest legitimate document needs. The defaults suit a desktop tool, not a shared service: a 5 KB document of nested ref-clips can reach the 1,000,000-object read limit with a peak near 390 MB.

## EDL input

`OtioSharp.Adapters.Cmx3600` bounds the work a hostile EDL can cause at the default options. Every limit can be raised for trusted input, and `EdlParseException.Limit` names the one that tripped. See [EDL adapter](EDL-adapter#read-limits) for what each counts.

| Option | Default | Bounds |
| --- | --- | --- |
| `MaxBytes` | 64 MiB | the input size |
| `MaxEvents` | 1,000,000 | event lines |
| `MaxCommentLines` | 1,000,000 | comment lines in the whole EDL, locators included |
| `MaxCommentLinesPerEvent` | 100,000 | comment lines of one event or one `SPLIT` pair |
| `MaxMarkers` | 250,000 | markers created in total, copies for every track and `SPLIT` event included |
| `MaxMarkersPerEvent` | 10,000 | locator (`LOC`) lines of one event or one `SPLIT` pair |
| `MaxObjects` | 2,000,000 | a work budget charged before every native object, metadata dictionary and metadata entry is created |
| `InvalidBytes` | `Refuse` | what happens to bytes that are not valid text: refused, or replaced with U+FFFD with `Replace` |

A line is limited to 8,192 characters and is not configurable. On the write side, `Cmx3600WriteOptions.MaxEvents` (1,000,000) bounds the children of the track and `MaxFallbackChildren` (5,000) bounds the children of a track that uses more than 16 distinct rates and so takes the slow path; more children are refused with `EdlNotSupportedException`. The writer reads the timeline directly and makes no copy unless the style is Premiere or the first track holds a transition, so do not modify the timeline from another thread during the call: the native lock keeps that memory-safe, but the output may mix old and new values or an exception may be raised.

Measured with 64 MiB inputs on Linux x64, in a process that also holds the input text (about 190 MB): `AA/V` events are refused after 9.6 s at 951 MB peak, `AA/V` events with dissolves after 8.1 s at 767 MB, and the heaviest accepted shape (a `SPLIT` pair followed by 8,000-character comment lines) reads in 6.2 s at 1.27 GB peak. Plan for about 1.3 GB above the input for the worst accepted input, and lower `MaxObjects` to shrink that.


## File bundles

`OtioSharp.Bundles` reads archives that may be hostile.

- Entry names are checked before anything is read or written: absolute paths, `..` segments, drive letters, alternate data streams, backslashes, control and formatting characters, reserved Windows names and names that differ only by case or Unicode normalization are refused with `BundleUnsafePathException` or `BundleFormatException`.
- Symbolic links and special files in an archive are refused with `BundleLinkException`. When writing, a media file that is itself a link is always refused, and a linked parent directory is refused only when `MediaRoots` is set; with `AllowAnyLocalFile` and no roots it is followed, so use `MediaRoots` for untrusted timelines.
- `BundleLimits` (immutable; `BundleLimits.Default` is shared and read only) caps the entry count (100,000), the size of one entry (64 GiB), the total (256 GiB) and the compression ratio (100 per entry from 256 bytes up, and for the whole archive from 1 MiB up, checked again while extracting). It also caps each entry name (`MaxEntryNameBytes`, 1,024 bytes), its depth (`MaxPathDepth`, 64 levels) and the sum of all entry names (`MaxTotalNameBytes`, 16 MiB), so the memory used for names grows with that sum and not with path depth. The central directory is walked and checked against the entry, name length, depth and name total limits before the zip library builds its entry list; to make sure every runtime reads the same directory, an archive is refused with `BundleFormatException` when its end record is not the last bytes of the file, when it names a disk other than 0, when its zip64 record is missing, malformed or disagrees with the end record, when a zip64 locator signature appears anywhere in the 29 bytes that start 48 bytes before the end record, wherever the end record sits in the file and however long the archive comment is, other than as the one real locator directly before it in an archive where an end-record field holds a 0xFFFF or 0xFFFFFFFF sentinel (some runtimes accept a locator at any of those positions; a real locator is refused when no field holds a sentinel), when the central directory records do not add up to exactly the declared size, or when the four bytes after the declared directory are not an end record signature. The locator check has one avoidable refusal: an archive, classic or zip64, is refused with `BundleFormatException` when the bytes `PK\x06\x07` appear anywhere from 48 to 20 bytes before the end record (in the last entry's name, comment or extra field, in the fixed CRC, size or offset fields, or, in a zip64 archive, in the zip64 end record), even when the bytes are not a locator; the check fails closed. An archive with exactly 65,535 entries is written as a classic archive with the count field set to 65,535 by Python and Info-ZIP and as a zip64 archive by the .NET writer; both are read. The same name limits are checked again on the entries the zip library actually yields, before any entry data is read. Declared sizes and checksums are verified while reading, so a header that lies is refused.
- `content.otio` is read with `OtioReadOptions`, so the size and depth limits of the core apply.
- Writes and extractions go through a temporary name beside the destination and are moved into place; an existing destination is never overwritten unless `BundleWriteOptions.Overwrite` is set for an `.otioz` file. When it replaces an existing regular file on Linux or macOS, the new file is created with the old file's permission bits less setuid, setgid, sticky and group or other write, so at most 0755 (a 0666 bundle becomes 0644); the bits are read from the opened file, never through a link, and applied through the open file before any data is written. If the destination is a link or not a regular file when the mode is read, the new file is 0600; a new destination is 0600 too. Owner, group, extended attributes and ACLs are not carried over, and a destination that is a symbolic link is refused. The final step is a rename over the destination, which replaces whatever is there, including a link swapped in after the check, without following it. If moving the extracted names into the destination fails part way, the names this call already moved are moved back, and only if they still look unchanged (same size and modification time, same entry count for a directory); if any cannot be taken back, `BundleRollbackException` lists them and carries the original failure. Such a failure, and a destination that changes during extraction, can also surface as a plain `IOException`. A directory that appears at a destination name between the check and the move can still be replaced if it is empty, because the operating system rename does that.
- The archive path given to `ReadOtioz` and `ExtractOtioz` is opened as an ordinary file. A path that is a FIFO or another blocking device waits until the other side opens it, so only pass paths you chose.
- `OtioObject.WriteFile` checks the write limits first, then streams the JSON into a temporary file beside the destination (created owner-only, 0600) and renames it over the destination, so a refused document leaves the destination untouched. A symbolic link at the path is replaced, never written through. The new file takes the mode of the regular file it replaces without setuid, setgid, sticky or group and other write bits (at most 0755), or 0600 when there is none or the path is a link. `OtioObject.WriteTo(Stream)` writes the same bytes to a stream in 64 KiB chunks and leaves the stream open.
- When writing, an oversize media file, a count of distinct sizes above `MaxEntries` and a size total above `MaxTotalBytes` are refused before identical-content hashing starts.
- `BundleWriteOptions.MediaRoots` confines which local files may be copied into a bundle and must be set for untrusted timelines; without it a write refuses unless `AllowAnyLocalFile` is set.

## Writing files

`OtioObject.WriteFile`, `Cmx3600.WriteFile`, `Fcpx.WriteFile` and `OtioBundle.WriteOtioz` follow one rule on Linux and macOS. The three text writers share one internal helper; the bundle writer builds its zip itself and uses the same mode rule.

| Step | Rule |
|---|---|
| Temporary file | Created in the destination folder with `CreateNew` and mode 0600, so it is owner-only from the moment it exists. The final mode is set through the open file handle, never by path, so a link swapped in at the temporary name cannot make the writer change another file's mode; a temporary name that has become a link before the rename fails the write with `IOException`. |
| Name collision | A file or link that already has the temporary name is never deleted or written. The name is 128 bits from the system random number generator, in hex. The writer retries with a new name, at most 3 attempts in all, then throws `IOException`. Only a temporary file this call created is ever removed. |
| Flush | The temporary file is flushed to disk before the rename. |
| Destination mode | The mode of the file found at the path, without setuid, setgid, sticky and group or other write bits (at most 0755). It is 0600 when there is no file, when the path is a symbolic link, a directory or a FIFO or other non-seekable file, when the file cannot be opened for reading (a process running as root can open it, so it keeps that mode), and on any platform other than linux-x64, linux-arm64 (glibc and musl) and osx-arm64. A block or character device is seekable, so it is treated like a regular file for the mode; the rename replaces the device node and never writes through it. A new `.otioz` is 0600 too. |
| Reading the mode | The destination is opened once with `O_NOFOLLOW` (and `O_NONBLOCK`, so a FIFO never blocks) using flag values fixed per verified platform, and the mode is read from that open handle, so a link swapped in at any moment cannot lend its target's mode. A platform without verified flags, or an `open` that cannot be resolved, gives 0600. |
| Replace | An atomic rename over the destination. A symbolic link at the path is replaced and its target is left alone. On Windows the new file inherits the permissions of the directory. |
| Failure | When the destination cannot be replaced (a directory, a locked file) or the write fails, `IOException` or `UnauthorizedAccessException` is thrown, the temporary file is removed and the original is left as it was. |

`Cmx3600.WriteFile` checks every refusal and limit before it creates the temporary file and then renders the text into it. `Fcpx.WriteFile` opens the temporary file first and streams the document into it through the writer that counts output characters; a write refused by a limit removes the temporary file. In both cases the destination and its folder are left unchanged.

`OtioBundle.WriteOtioz` and the `.otiod` writer also write through a temporary name (a GUID, which has 122 random bits) and move it into place. An existing `.otioz` is replaced only with `BundleWriteOptions.Overwrite`, and a destination that is a symbolic link is refused. See the file bundles section above.

## Native library location

`OTIOSHARP_NATIVE_DIR` makes OtioSharp load the native library from the directory it names. Treat it like any other library search path and do not let untrusted users set it. The search is closed: only the variable's directory, `runtimes/<rid>/native` and the application directory are tried, and a miss throws `DllNotFoundException` instead of falling back to the operating system search path. See [Native packages and platforms](Native-packages-and-platforms#where-the-library-is-loaded-from).

## Residual risks and guidance for services

These costs and gaps are accepted at the default limits:

- `MaxDepth` values above the default 256 (up to 1,024) use a recursive parse that is not proven on a default 1 MiB Windows stack; 256 is.
- OpenTimelineIO 0.18.1 leaks about 1 KiB for each failed read of a known schema with a version that is too high (for example `Clip.99`).
- A hostile input at the defaults can cost: an `.otio` up to about 1.1 GiB and 8 s under the process-wide native lock, an EDL about 1.3 GB above the input and 10 s, a 5 KB FCPXML of nested ref-clips up to 1,000,000 objects (about 390 MB), and a bundle extraction that writes up to 256 GiB.

A service that takes untrusted input should lower the read limits, keep reads off latency-sensitive threads or run them in a separate process, set `BundleWriteOptions.MediaRoots` when it writes bundles, never pass paths that users choose, and never let untrusted users set `OTIOSHARP_NATIVE_DIR`.

## Native binary hardening

Native binaries are built with stack protector, `_FORTIFY_SOURCE`, full RELRO and a non-executable stack on Linux, and with control-flow guard, CET compatibility and ASLR on Windows. Exported symbols are restricted to the `otio_` prefix.

## Threading

The OpenTimelineIO object graph is not thread-safe, and native calls are serialized by one lock (see [Locking while writing](#locking-while-writing)). See [Reading and writing](Reading-and-writing#behavior-notes).

### Locking while writing

- Every native call, including a write, runs under one process-wide lock. `WriteTo` keeps that lock for the whole write, including each `Stream.Write` of the caller's stream, because the tree must not change while it is serialized. A slow stream (a network or pipe stream) therefore stalls every other OtioSharp call in the process, and a stream that waits for another thread that uses OtioSharp deadlocks. Pass a fast stream, or use `WriteFile`, which holds the lock only while it writes a local temporary file.
- A stream that calls OtioSharp on the same thread while it is being written to (for example one that edits the object being serialized) is refused: the call throws `InvalidOperationException` and `WriteTo` rethrows it. The guard covers every call that goes through an `OtioObject`; it is a diagnostic for honest mistakes, not a security boundary against code that already runs in your process.
- When the stream makes the write stop, the native library reports code 3 with the message "the output sink stopped the write"; managed code never shows it, because `WriteTo` rethrows the stream's own exception.
