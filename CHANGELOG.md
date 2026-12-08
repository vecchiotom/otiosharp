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
  cold process, writing a 50,000-clip timeline (125 MB of JSON) now grows the peak resident set by
  about 4 MiB instead of about 355 MiB.
- Wiki pages "Known differences from the Python adapters" and "Errors and exception types".

### Fixed

- `OtioSharp.Bundles`: Unix file checks read `errno` through `SetLastError`.
- `OtioSharp.Bundles`: on Windows, a media root below a junction, behind a chain of junctions, behind a
  directory symlink to a junction, or named by an 8.3 short name works and stays confined, because
  the root is resolved once from its own handle.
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
