# Known differences from the Python adapters

OtioSharp ports the OpenTimelineIO `cmx_3600`, `fcpx_xml`, `otioz` and `otiod` adapters. Where upstream silently drops or truncates content, this port refuses with a named exception, so a lossy conversion never goes unnoticed. This page lists each difference, the code you see, and what to do. For the exception types themselves, see [Errors and exception types](Errors-and-exception-types).

## FCPXML

Reading refuses what upstream ignores, unless you opt out. Each row names the `FcpxException.Code`.

| What the document holds | Default behavior | Code | What to do |
| --- | --- | --- | --- |
| Transitions, filters, titles, retimes, multicam clips (`mc-clip`), sync clips (`sync-clip`), collections and any other element the reader does not model | The read throws `FcpxUnsupportedException`, naming the first element and its path. | `unsupported-element` | Set `FcpxReadOptions.UnsupportedElements` to `FcpxUnsupportedElements.Drop` to read as upstream does. Use the read overloads with an `out IReadOnlyList<FcpxDroppedElement>` parameter to get the skipped names back (at most 1000, then one summary entry). |
| Roles (`audioRole`, `videoRole` and similar attributes) | The attributes are not read and not kept. No error is raised, because roles are attributes and not elements. | none | Read the document yourself if you need roles; the timeline carries no role metadata. |
| NTSC frame rates such as 29.97 and 23.98 | Read as integer rates (29 and 23), as upstream does, with durations truncated. A timeline read this way cannot be written back (`unsupported-frame-rate`). | `unsupported-frame-rate` on write | Set `ExactRates` on `FcpxReadOptions` and on `FcpxWriteOptions`. See [FCPXML adapter](FCPXML-adapter#exact-ntsc-rates). |
| Drop-frame timecode (`tcFormat`) | Neither read nor written, as upstream. | none | None needed: FCPXML times are rational seconds. |

Writing refuses what upstream drops or breaks.

| What the timeline holds | Code | What to do |
| --- | --- | --- |
| A transition | `unsupported-transition` | Remove the transition before writing. |
| Effects (retimes, filters) | `unsupported-effect` | Remove the effects before writing. |
| A disabled item | `unsupported-disabled` | Enable the item or remove it. |
| A track kind other than `Video` or `Audio` | `unsupported-track-kind` | Change the kind or remove the track. |
| A media reference other than `ExternalReference` | `unsupported-media-reference` | Replace it with an `ExternalReference`. |
| A clip without a source range, or an external reference without an available range | `missing-source-range`, `missing-available-range` | Set the range. |
| A connected clip on an upper track with no clip underneath | `connected-clip-without-parent` | Add a clip or gap on the first video track under it. |
| A frame rate with no FCPXML frame duration | `unsupported-frame-rate` | Use a supported rate; see the exact rates in [FCPXML adapter](FCPXML-adapter#exact-ntsc-rates). |
| A metadata value of the wrong shape under the `fcpx` key (not a string, dictionary or list as the writer expects) | `invalid-metadata` | Fix the metadata to the shape the reader produces. |
| A track nested in a track, a stack child that is not a track, a clip with no range in its parent, or a connected clip nested more than one level below its track | `unsupported-nesting` | Flatten the structure to stacks of tracks. |
| A written element referring to a format that was not written | `internal-structure` | Report it as a bug; it indicates a timeline the writer could not lay out. |
| A character XML cannot hold, or an invalid XML name | `invalid-xml-character`, `invalid-xml-name` | Remove the character or rename the key. |

Other differences: input larger than `MaxBytes` raises `input-too-large`; the XML parser refuses a DOCTYPE with anything beyond its name (`dtd-refused`, `FcpxSecurityException`); media URLs are never opened and the format name is always empty because the upstream `ffprobe` call is not ported; input, element, attribute and work limits raise `FcpxLimitException`.

## EDL (CMX 3600)

| Difference | Code | What to do |
| --- | --- | --- |
| Writing a track that holds a nested composition, or a transition next to one, raises. Upstream drops such children silently. | `EdlNotSupportedException` | Flatten the nested composition before writing. |
| Writing a clip without a source range raises. | `EdlNotSupportedException` | Set `SourceRange` on every clip. |
| Writing refuses line breaks and control characters in any value. Tabs are allowed, except in reel names. | `EdlNotSupportedException` | Clean the name or comment. |
| Reading refuses input over `Cmx3600ReadOptions.MaxBytes` (64 MiB) and more than `MaxEvents` (1,000,000) events. | `EdlParseException` | Raise the limit for a trusted file, or split the EDL. |
| Reading also refuses more comment lines, locators, markers and work than the other read limits allow (see the EDL page). | `EdlParseException` | Raise the matching option for a trusted file. |
| Reading refuses bytes that are not valid text. Upstream 0.18.1 decodes strictly as UTF-8 too, but fails on a byte order mark and on UTF-16 or UTF-32 files; this port skips a UTF-8 byte order mark and reads UTF-16 and UTF-32 files that start with one. | `EdlParseException` (`EdlLimit.InvalidText`) | Set `InvalidBytes` to `Replace` to read with U+FFFD in place of invalid bytes. |
| Overlapping or disagreeing record timecode raises. | `EdlParseException` | Set `IgnoreTimecodeMismatch` to repair it. |
| An invalid timecode or frame number at the rate in use raises, where upstream raises a Python `ValueError`. | `EdlTimecodeException` | Pass the right `Cmx3600ReadOptions.Rate`. |

## Bundles (.otioz and .otiod)

| Difference | Code | What to do |
| --- | --- | --- |
| A write copies only files below `BundleWriteOptions.MediaRoots`. Without roots it refuses unless `AllowAnyLocalFile` is set. | `BundleMediaOutsideRootException` | Set `MediaRoots` to the media directories, or `AllowAnyLocalFile` for timelines you wrote yourself. |
| Reading treats the archive as hostile: unsafe entry names, symbolic links, duplicates, wrong sizes and zip bombs are refused. | `BundleUnsafePathException`, `BundleLinkException`, `BundleFormatException`, `BundleLimitException` | Repack the bundle with this library, or raise `BundleLimits` for a trusted archive. |
| An existing destination is never overwritten. | `BundleDestinationException` | Set `Overwrite` (`.otioz` only) or choose another path. |
| Two different files with one name raise; names compare case-insensitively after Unicode normalization. Identical files are stored once by default. | `BundleNameCollisionException` | Set `NameCollisions` to `NameCollisionPolicy.Rename`. |
| A reference that is not a local file raises under the default policy, as upstream. A file that changes while it is copied also raises. | `NotAFileOnDiskException` | Use `MediaPolicy = MissingIfNotFile` or `AllMissing`. |
| Only `file:` URLs and relative paths are copied; nothing is fetched from the network. | `NotAFileOnDiskException` | Download the media first. |
