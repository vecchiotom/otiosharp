# Parity with the upstream fcpx_xml adapter

The C# port in `src/OtioSharp.Adapters.Fcpx` is checked against the Python adapter, which acts as a
test oracle only. Python is never a build, test or run-time dependency: the expected outputs are
committed under `expected/` and the tests only read them.

## What the oracle is

OpenTimelineIO 0.18 no longer ships the fcpx_xml adapter in the core package. It lives in the separate
`otio-fcpx-xml-adapter` package. The oracle is therefore:

- `opentimelineio==0.18.1` (the same core version OtioSharp bundles), and
- `otio-fcpx-xml-adapter==1.0.0`: git tag `v1.0.0`, commit `09e76ab1505805563e1210c6f265325b9a2ce242`,
  sdist sha256 `78919c194f078f57ce9a6464c1c607a494499aaab3d8c35159ce5e71d5fcd235`. The adapter source
  on the later `main` commit `c61839e` is byte for byte the same.

The upstream module imports `xml.etree.cElementTree`, which Python removed in 3.9. The oracle script
aliases it to `xml.etree.ElementTree` before the adapter is imported; the adapter source is untouched.
The oracle runs with only the virtual environment on `PATH`, so the adapter's `ffprobe` call can never
find a binary, and it refuses to run if one is visible.

## Layout

| Path | Content |
| --- | --- |
| `regenerate.py` | Builds a throwaway virtual environment under the system temp directory, installs the two packages above, runs the oracle and rewrites `expected/` and `fixtures/inline/`. Never run by the tests. |
| `fixtures/*.fcpxml` | The five upstream sample documents, byte for byte. |
| `fixtures/inline/*.fcpxml` | FCPXML documents written by `regenerate.py`: spine, gaps, connected clips, nested lanes, markers, compound clips, missing media, containers, metadata, frame rates and error cases. |
| `expected/manifest.json` | One entry per case: input, options and the expected outcome (an OTIO file, FCPXML text, nothing, or the Python error type). |
| `expected/read/*.otio` | FCPXML to OTIO output of the Python adapter. |
| `expected/write/*.input.otio`, `expected/write/*.fcpxml` | The OTIO given to the Python writer and the FCPXML it returned. The round trip of every readable case is also a writer case. |

## How the tests compare

- Reads: the C# result is serialized and parsed back once, then compared with `is_equivalent_to`, which
  covers every field including metadata. Upstream sample documents are read in drop mode because they
  hold transitions, filters and collections that upstream ignores; the inline documents are read in
  the default refuse mode.
- Writes: both texts are parsed and canonicalized (attributes sorted, insignificant whitespace
  dropped) before they are compared, so only the content has to agree and not the pretty-printing.
  Every written document is also read back and compared with the read of the Python output.
- Errors: every Python error must surface as a named `FcpxException`.

## Exact rates have no oracle
`FcpxReadOptions.ExactRates` and `FcpxWriteOptions.ExactRates` have no Python comparison: the upstream adapter truncates every NTSC rate to an integer, so it cannot produce the expected output. The default mode stays under the parity suite above, unchanged. Exact mode is covered by `ExactRateTests.cs` on the documents in `fixtures/ntsc/` (29.97 drop frame and non-drop frame, 23.976 and 59.94, written in the shape of Final Cut exports): read to write to read equivalence with `is_equivalent_to`, fixed frame counts, and the named refusals.
## Known deviations

`ParityTests.ReadDeviations` and `ParityTests.WriteDeviations` list every case where the port
intentionally differs: Python returns `None` or silently emits a broken or lossy document, and the port
throws a named, coded exception instead. The reasons are in the package README.

## Regenerating

    python3 tests/OtioSharp.Adapters.Fcpx.Tests/Parity/regenerate.py

It uses `uv` when available (Python 3.12 by default, override with `OTIO_ORACLE_PYTHON`) and falls back
to `python -m venv`. `--refresh-fixtures` downloads the `otio-fcpx-xml-adapter` 1.0.0 source
distribution, verifies its checksum and replaces the five sample documents. Review the diff before
committing regenerated files.

## Provenance and license

The sample documents in `fixtures/`, the documents and timeline builders in `regenerate.py`, and the
files under `expected/` derive from the OpenTimelineIO fcpx_xml adapter and its tests, Copyright
Contributors to the OpenTimelineIO project, licensed under the Apache License, Version 2.0. The upstream
project is https://github.com/OpenTimelineIO/otio-fcpx-xml-adapter and
https://github.com/AcademySoftwareFoundation/OpenTimelineIO.
