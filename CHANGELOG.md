# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions
follow the git tags (`vX.Y.Z-preview.N`).

## [Unreleased]

### Changed

- `OtioSharp.Bundles`: Unix file checks read `errno` through `SetLastError`, a media root behind a
  junction, subst drive or short name on Windows is resolved once from its own handle, and the
  `BundleLinkException` documentation says that a special media file raises `NotAFileOnDiskException`.
- `OtioSharp.Adapters.Fcpx` and `OtioSharp.Adapters.Cmx3600`: a failing, disposed or unreadable caller-supplied
  stream is reported as `FcpxParseException` (`io-error`) or `EdlParseException`.
- Continuous integration installs `cmake` and `ninja` from a hash-pinned requirements file and the
  glibc-floor job installs a pinned .NET SDK version.

### Tests

- Bundle parity cases for duplicate content and for absolute `file:` URLs of a directory with an
  awkward name, isolated `BoundedStream` checks, an all-missing `.otiod` round trip, and expected
  exception types for every EDL and FCPXML write error case.
- A 100,000-clip exact-rate FCPXML document with 18-digit rationals reads within time and memory bounds.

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
[0.1.0-preview.2]: https://github.com/vecchiotom/otiosharp/compare/v0.1.0-preview.1...v0.1.0-preview.2
[0.1.0-preview.1]: https://github.com/vecchiotom/otiosharp/releases/tag/v0.1.0-preview.1
