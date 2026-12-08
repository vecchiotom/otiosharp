# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions
follow the git tags (`vX.Y.Z-preview.N`).

## [Unreleased]

## [0.1.0-preview.3] - Unreleased

### Added

- XML documentation on the whole public API of `OtioSharp`, `OtioSharp.Adapters.Cmx3600`,
  `OtioSharp.Adapters.Fcpx` and `OtioSharp.Bundles`. CS1591 is an error, so every public member is
  documented.
- `OtioObject.WriteTo(Stream)` and `OtioObject.WriteFile(string)` stream the OTIO JSON to a stream in
  chunks of at most 64 KiB or to a file (through a temporary file in the same folder), so neither a
  managed nor a native copy of the whole document exists. The bytes equal the UTF-8 encoding of
  `ToJson`. The native library has one new function, `otio_write_stream`, which feeds a callback.
  The OpenTimelineIO serializer is extended at build time by `native/otio_c/patches`, applied to a
  generated translation unit that includes the unmodified submodule file after a SHA-256 check. In a
  fresh process, writing a 50,000-clip timeline (125 MB of JSON) with `WriteFile` now grows the peak
  resident set by about 4 MiB. The baselines are about 355 MiB for `ToJson` plus `File.WriteAllText`
  in preview.2 and about 236 MiB for the buffered `otio_write_buffer` version of this feature.
- Wiki pages "Known differences from the Python adapters" and "Errors and exception types".
- `THIRD-PARTY-NOTICES.txt` at the root of all nine packages: the notices and licence texts of
  OpenTimelineIO (Apache-2.0), Imath (BSD-3-Clause) and RapidJSON (MIT), which the native packages
  link statically.
- `OtioSharp.Bundles`: three new immutable `BundleLimits` members, `MaxEntryNameBytes` (1,024),
  `MaxPathDepth` (64) and `MaxTotalNameBytes` (16 MiB), each refused with `BundleLimitException`
  whose `Limit` names the property.
- `OtioSharp.Bundles`: `BundleRollbackException` lists the extracted names that could not be put
  back when moving them into the destination fails part way.
- `OtioSharp.Adapters.Cmx3600`: read options `MaxCommentLines` (1,000,000),
  `MaxCommentLinesPerEvent` (100,000), `MaxMarkers` (250,000), `MaxMarkersPerEvent` (10,000),
  `MaxObjects` (2,000,000, a work budget) and `InvalidBytes` (`Refuse` by default, or `Replace`);
  `EdlParseException.Limit` (`EdlLimit`) names the limit that tripped.
- `OtioSharp.Adapters.Cmx3600`: write options `MaxEvents` (1,000,000) and `MaxFallbackChildren`
  (5,000), refused with `EdlNotSupportedException`.
- `OtioSharp.Adapters.Fcpx`: write options `MaxWork` (10,000,000, code `work-limit-exceeded`) and
  `MaxOutputChars` (64 Mi characters, code `output-limit-exceeded`), both refused with
  `FcpxLimitException`.

### Changed

- `Cmx3600.Write` and `Cmx3600.WriteFile` no longer copy the whole timeline when the first track holds
  no transition and the style is not Premiere, because only transitions and the Premiere style change
  the objects they read during a write. In a fresh process, writing a
  50,000-clip timeline now grows the peak resident set by about 18 MiB instead of about 208 MiB. The
  output bytes are unchanged, and a track with a transition is still written from a copy so the input
  is never modified.

### Fixed

- `OtioObject.WriteFile`, `Cmx3600.WriteFile`, `Fcpx.WriteFile` and `OtioBundle.WriteOtioz` share one
  safe-write rule, and the three text writers run it from one internal helper. `Cmx3600.WriteFile`
  and `Fcpx.WriteFile` no longer delete a file that already has their temporary name when creating
  their own failed on that collision (the name was 32 random bits); a collision is retried with a new
  128-bit name, at most 3 attempts in all, and then throws `IOException`. Only a temporary file the
  call created is removed.
- The mode of the file being replaced is read from the destination opened once with `O_NOFOLLOW`
  instead of checking for a link and then reading the mode by path, so a link swapped in between
  cannot lend its target's permission bits to the new file. The mode is 0600 when there is no file,
  the path is a link, or the file cannot be opened for reading.
- Breaking: `OtioBundle.WriteOtioz` creates a new `.otioz` owner-only (0600) on Linux and macOS
  instead of with the default mode of the process (normally 0644), like the other writers. Replacing
  an existing file with `Overwrite` still keeps its mode, at most 0755. Call `File.SetUnixFileMode`
  afterwards when a bundle must be group or world readable.
- `OtioSharp.Bundles`: a failed move of extracted names puts back the names already moved when they
  still look unchanged (same size and modification time); any that cannot be taken back are listed in
  a `BundleRollbackException`.
- `OtioSharp.Adapters.Cmx3600`: `WriteFile` checks every refusal first, writes a temporary file in the
  destination directory and renames it over the destination, so a refused write leaves the
  destination unchanged and a symbolic link at the path is replaced, not followed. The new file keeps
  the old file's permission bits less setuid, setgid, sticky and group or other write, or is 0600
  when there was none or the path is a link.
- `OtioSharp.Adapters.Cmx3600`: a multi-track event keeps the original on the first track instead
  of leaving it unattached, the timeline is disposed when a read fails, lines are read one at a time,
  and record positions are computed in one pass instead of one walk per event (20,000 clips took
  24 s).
- `OtioSharp.Bundles`: Unix file checks read `errno` through `SetLastError`.
- `OtioSharp.Bundles`: on Windows, a media root below a junction, behind a chain of junctions, behind a
  directory symlink to a junction, or named by an 8.3 short name works and stays confined, because
  the root is resolved once from its own handle.
- `OtioSharp.Adapters.Fcpx`: `WriteFile` writes a temporary file in the destination directory and
  renames it over the destination, so a refused write leaves the destination unchanged and a
  symbolic link at the path is replaced, not followed. The new file keeps the old file's permission
  bits less setuid, setgid, sticky and group or other write, or is 0600 when there was none or the
  path is a link.
- `OtioSharp.Adapters.Fcpx`: the writer computes the offsets of a track in one pass instead of one
  native range lookup per item, and bounds its work and its output size.
- `OtioSharp.Adapters.Fcpx` and `OtioSharp.Adapters.Cmx3600`: a failing, disposed or unreadable
  caller-supplied stream is reported as `FcpxParseException` (`io-error`) or `EdlParseException`.
- Benchmarks pass explicit read options with `MaxBytes` raised to 512 MiB, because the generated
  50,000-clip `.otio` file is larger than the default 64 MiB read limit, which refuses it by design.
- Native read of an untrusted `.otio`: a hostile document can no longer cost several GiB of memory or
  many minutes of CPU under the process-wide native lock. Every parse is pre-scanned in one linear
  pass and refused past the new limits below.
- Native library loading no longer falls back to the operating system search path (planting risk).
- Downgrading with a version manifest that names a schema the native library does not register no
  longer crashes; such names are ignored.
- Writing, cloning, downgrading, comparing and searching an object tree nested deeper than 64 levels,
  or sharing a child so that the walk exceeds 1,000,000 nodes (300,000 when comparing), is refused instead of exhausting the stack.
- `otio_read_file` opens without blocking and refuses anything that is not a regular file.

### Changed

- `OtioSharp.Bundles`: the reader walks the central directory before any entry is built, so
  entry-name memory grows with the total name length and not with path depth. Media sizes and the
  number of distinct sizes are checked against `MaxEntryBytes`, `MaxEntries` and `MaxTotalBytes`
  before identical-content hashing. An archive is refused when its central directory records do not
  add up to the declared size, or when a zip64 locator signature appears in the 29 bytes that start
  48 bytes before the end record, except as the one real locator.
- `OtioSharp.Bundles`: overwriting an existing `.otioz` keeps the old file's permission bits on
  Linux and macOS, less setuid, setgid, sticky and group or other write (at most 0755). A link at
  the destination stays refused.
- Breaking: `OtioSharp.Adapters.Cmx3600`: an event with more than 100,000 comment lines, or an EDL that needs
  more than 2,000,000 work units (about 200,000 single-track events or about 66,000 `AA/V` events), is refused at the default options.
  Raise the options for trusted input.
- Breaking: `OtioSharp.Adapters.Fcpx`: namespace declarations now count toward the `MaxAttributes` total and
  the `MaxAttributeLength` limit, and namespace URIs count toward `MaxDistinctNames` and `MaxNameLength`.
  A document that preview.2 read may now be refused (`too-many-attributes`, `attribute-too-long`,
  `too-many-names`, `name-too-long`); raise the read options for trusted input.
- Breaking: `OtioSharp.Adapters.Fcpx`: with exact rates, a gap computed from the offset difference is checked
  against `MaxFrames`, and a larger gap is refused.
- Breaking: `OtioSharp.Adapters.Fcpx`: the writer also refuses a time value whose length in seconds (value divided by rate) is larger than `MaxFrames` (`number-out-of-range`); before, only its frame count was checked.
- `OtioSharp.Adapters.Fcpx`: the writer finds the parent of a connected clip in O(n log n) time instead of
  quadratic time.
- `OtioObject.ReadFile`, `ReadStream` and `ReadString` read the document once into one buffer
  instead of keeping several copies. Limits and error codes are unchanged.
- Breaking: the native ABI version is 5. The native packages and `OtioSharp` must be the same version.
- Breaking: `OtioReadOptions` has four new immutable limits, `MaxObjects` (200,000), `MaxValues`
  (3,000,000), `MaxWork` (33,554,432) and `MaxObjectDepth` (64), applied by `ReadFile`, `ReadString`,
  `ReadStream`, bundle `content.otio` reads and metadata conversion. Documents that preview.2 read
  may now be refused; raise the limits per call for large trusted files.
- Breaking: new `OtioException` codes: 9 too many objects, 10 objects nested too deeply, 11 too many
  values, 12 too much parse work, 13 object references (`OTIO_REF_ID`) refused, 14 not a regular file.
  Code 7 is also raised for a tree too deep to write or clone.
- Breaking: when no native library is found in `OTIOSHARP_NATIVE_DIR`, `runtimes/<rid>/native` or the
  application directory, loading throws `DllNotFoundException` listing those paths instead of using the
  operating system search path. `win-arm64`, `win-x86` and `osx-x64` have no package and are named
  unsupported. A relative `OTIOSHARP_NATIVE_DIR` is resolved to a full path.
- Comparing a tree nested deeper than 64 levels with `IsEquivalentTo` returns `false`.
- The `BundleLinkException` documentation says that a special media file raises
  `NotAFileOnDiskException`.
- The native build installs `cmake` and `ninja` from a hash-pinned requirements file, and the
  glibc-floor job installs a pinned .NET SDK version.
- `Cmx3600.WriteFile` renders the EDL straight into the temporary file instead of building the whole
  text first, an EDL event reads each clip's metadata once instead of three times, and
  `Cmx3600.ReadStream` and `ReadFile` size the read buffer from the seekable stream length. The text
  written is unchanged.
- The benchmark writes the `.otio` file with `WriteFile`.
- The 50,000-clip Python benchmark run uses 6 pyperf worker processes instead of 20.
- The benchmark comparison reports the input file size per row.

### Tests

- Test coverage: bundle parity cases against the Python oracle, isolated `BoundedStream` checks,
  an all-missing `.otiod` round trip, expected exception types for every EDL and FCPXML write error
  case, and a 100,000-clip exact-rate FCPXML document.

## [0.1.0-preview.2]

### Added

- `OtioSharp.Adapters.Cmx3600`: a C# port of the OpenTimelineIO `cmx_3600` adapter that reads and
  writes CMX 3600 EDL text, with a parity suite against the Python adapter. The writer accepts tabs and refuses line breaks,
  and the reader refuses nested compositions. Reads are bounded by `MaxBytes` (input size) and
  `MaxEvents` (event count).
- `OtioSharp.Adapters.Fcpx`: a C# port of the OpenTimelineIO `fcpx_xml` adapter that reads and
  writes FCPXML. It refuses with a named error where upstream silently drops content, and it
  bounds its input with `MaxBytes`, `MaxWork`, `MaxCopiedChars` and `MaxDistinctNames`. NTSC rates
  are read as integers by default, like upstream. `MaxAttributes` defaults to 3,000,000 (real
  exports hold 2.1 to 2.3 million attributes per 64 MiB).
- `OtioSharp.Adapters.Fcpx`: opt-in `ExactRates` read and write options with exact 24000/1001,
  30000/1001, 60000/1001 and 120000/1001 frame durations and no truncation of durations. The
  default mode is unchanged.
- A benchmark harness in `bench/` that compares OtioSharp with the Python `opentimelineio`
  package, and a `bench` workflow that runs on manual dispatch only. No numbers are published yet.
- `OtioSharp.Bundles`: a C# port of the `otioz` and `otiod` adapters for `.otioz` and `.otiod`
  bundles, with limits against hostile archives and media confinement through `MediaRoots`
  (`AllowAnyLocalFile` opts out). The bundle code is tested on glibc 2.31, above the glibc 2.28 floor of the native libraries.
- README examples, a sample project, and a generated wiki with an API reference that is synced by
  a workflow.
- XML documentation for the public API.

### Changed

- **Breaking:** `OtioReadOptions.Default` is now an immutable shared instance with no setter, and
  the process-wide read settings are removed. Pass options on each call, or derive a copy:
  `OtioReadOptions.Default with { MaxDepth = 64 }`.

## [0.1.0-preview.1]

### Added

- Object model over the native shim: typed managed wrappers and the opentime structs.
- Native packages for five runtime identifiers: `win-x64`, `linux-x64`, `linux-musl-x64`,
  `linux-arm64` and `osx-arm64`.
- Packaging of the managed `OtioSharp` library for `net8.0` and `net10.0`, with symbol packages
  and SourceLink, and a release workflow that publishes to nuget.org with trusted publishing.

### Changed

- Equality and epsilon semantics match opentime, and media references are exposed.
- Files are read once under a size limit, and the same buffer is checked for depth and parsed.
  A file that cannot be opened fails closed, and read limits are validated.

[Unreleased]: https://github.com/vecchiotom/otiosharp/compare/v0.1.0-preview.2...HEAD
[0.1.0-preview.3]: https://github.com/vecchiotom/otiosharp/compare/v0.1.0-preview.2...v0.1.0-preview.3
[0.1.0-preview.2]: https://github.com/vecchiotom/otiosharp/compare/v0.1.0-preview.1...v0.1.0-preview.2
[0.1.0-preview.1]: https://github.com/vecchiotom/otiosharp/releases/tag/v0.1.0-preview.1
