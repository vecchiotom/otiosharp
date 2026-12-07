# Parity with the upstream cmx_3600 adapter

The C# port in `src/OtioSharp.Adapters.Cmx3600` is checked against the Python adapter, which acts as a
test oracle only. Python is never a build, test or run-time dependency: the expected outputs are
committed under `expected/` and the tests only read them.

## What the oracle is

OpenTimelineIO 0.18 no longer ships the cmx_3600 adapter in the core package. It lives in the separate
`otio-cmx3600-adapter` package. The oracle is therefore:

- `opentimelineio==0.18.1` (the same core version OtioSharp bundles), and
- `otio-cmx3600-adapter==1.0.0` (the adapter source that was ported and whose tests were transcribed).

## Layout

| Path | Content |
| --- | --- |
| `regenerate.py` | Builds a throwaway virtual environment under the system temp directory, installs the two packages above, runs the oracle and rewrites `expected/`. Never run by the tests. |
| `fixtures/*.edl`, `fixtures/enabled.otio` | The upstream adapter sample data, byte for byte. |
| `fixtures/inline/*.edl` | EDL text transcribed from the upstream tests, plus cases added for this port (drop frame, SPLIT, channel shorthands, locators, CDL, speed effects, error cases). Written by `regenerate.py`. |
| `expected/manifest.json` | One entry per case: input, options and the expected outcome (an OTIO file, EDL text, or the Python error type). |
| `expected/read/*.otio` | EDL to OTIO output of the Python adapter. |
| `expected/write/*.input.otio`, `expected/write/*.edl` | The OTIO timeline given to the Python writer and the EDL text it returned. Writer cases also reuse the read outputs as inputs. |

## How the tests compare

- Reads: the C# result is serialized and parsed back once (so both sides go through the same JSON number
  parsing of the core), then compared with `is_equivalent_to`. The comparison covers every field,
  including metadata.
- Writes: the text is compared after normalizing line endings and trailing whitespace.
- Errors: the Python error type must map to a named C# exception. `EDLParseError` maps to
  `EdlParseException` and `NotSupportedError` to `EdlNotSupportedException`. Errors that the Python
  adapter lets escape as `ValueError`, `IndexError`, `ZeroDivisionError`, `AttributeError` or `TypeError`
  must surface as a named `EdlException`; see `ParityTests.KnownDeviations`.

## Regenerating

    python3 tests/Parity/regenerate.py

It uses `uv` when available (Python 3.12 by default, override with `OTIO_ORACLE_PYTHON`) and falls back
to `python -m venv`. `python3 tests/Parity/regenerate.py --refresh-fixtures` downloads the
`otio-cmx3600-adapter` 1.0.0 source distribution, verifies its checksum and replaces `fixtures/` sample
data. Review the diff before committing regenerated files.

## Provenance and license

The sample data in `fixtures/`, the EDL strings and timeline builders in `regenerate.py`, and the files
under `expected/` derive from the OpenTimelineIO cmx_3600 adapter and its tests, Copyright Contributors
to the OpenTimelineIO project, licensed under the Apache License, Version 2.0. The upstream project is
https://github.com/OpenTimelineIO/otio-cmx3600-adapter and https://github.com/AcademySoftwareFoundation/OpenTimelineIO.

## The FCPXML adapter

The FCPXML port has its own parity suite next to its tests, in
`tests/OtioSharp.Adapters.Fcpx.Tests/Parity`. It uses `opentimelineio==0.18.1` and
`otio-fcpx-xml-adapter==1.0.0` (git tag `v1.0.0`, commit `09e76ab1505805563e1210c6f265325b9a2ce242`);
see the README there.
