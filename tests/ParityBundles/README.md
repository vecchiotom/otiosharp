# Parity with the upstream otioz and otiod adapters

The C# port in `src/OtioSharp.Bundles` is checked against the Python adapters, which act as a test
oracle only. Python is never a build, test or run-time dependency: the expected outputs are committed
under `expected/` and the tests only read them.

## What the oracle is

`opentimelineio==0.18.1`, the same core version OtioSharp bundles. It contains the `otioz`, `otiod` and
`file_bundle_utils` adapter modules that were ported.

## Layout

| Path | Content |
| --- | --- |
| `regenerate.py` | Builds a throwaway virtual environment under the system temp directory, installs the pinned package, runs the oracle and rewrites `inputs/` and `expected/`. Never run by the tests. |
| `fixtures/*.png`, `fixtures/screening_example.otio` | The upstream sample data used by `tests/test_otioz.py` and `tests/test_otiod.py`, byte for byte. |
| `fixtures/collide/`, `fixtures/identical/` | A file that has the same name as another one but different content, and one with identical content. |
| `inputs/*.otio` | The timelines given to the oracle: the upstream screening example with its media references replaced by relative, absolute and unusable ones. `@@FIXTURES_URL@@` stands for the fixtures directory. |
| `expected/manifest.json` | One entry per case: input, options and the expected outcome. |
| `expected/*.content.otio` | The `content.otio` the Python adapter wrote for each bundle case. |
| `expected/write.otioz.mixed_paths.otioz` | A bundle written by the Python adapter, read by the C# tests. |
| `expected/read.*.otio` | What the Python adapter returned when reading a bundle. `@@BUNDLE_URL@@` stands for the bundle directory. |

## Coverage

18 cases, each run by `ParityTests`:

- Write `.otioz` and `.otiod` with the default policy, with `MissingIfNotFile` and with `AllMissing`
  (12 cases of entries, content, version file and media bytes).
- Errors: an `http` URL and a missing file under `ErrorIfNotFile`, and a name collision, for both
  formats (`NotAFileOnDisk` and `OTIOError` map to `NotAFileOnDiskException` and
  `BundleNameCollisionException`).
- `dryrun` size.
- Read an `.otiod` with relative and with absolute media references, and read the archive the Python
  adapter wrote.

## How the tests compare

- Entry names are compared as lists: the same names in the same order for archives, the same sorted set
  for directories. Media bytes must equal the fixture, `version.txt` must read `1.0.0`.
- `content.otio` is parsed and compared with `is_equivalent_to` against the oracle's file, so every
  field is covered.
- Errors: the Python error type must map to a named C# exception.

## Known deviations

`deviation.*` cases record behavior where OtioSharp intentionally differs. Today there is one: two
different paths with identical content and the same name make the Python adapter raise `OTIOError`;
OtioSharp stores the file once. See "Differences from upstream" in `src/OtioSharp.Bundles/README.md`.
Replaced media references keep their name, range and metadata in C#, which the parity inputs do not
exercise (they are plain references); `BundleTests` covers it.

## Regenerating

    python3 tests/ParityBundles/regenerate.py

It uses `uv` when available (Python 3.12 by default, override with `OTIO_ORACLE_PYTHON`) and falls back
to `python -m venv`. Review the diff before committing regenerated files.

## Provenance and license

The sample data in `fixtures/`, the scenarios in `regenerate.py` and the files under `expected/` derive
from the OpenTimelineIO project and its tests, Copyright Contributors to the OpenTimelineIO project,
licensed under the Apache License, Version 2.0. The upstream project is
<https://github.com/AcademySoftwareFoundation/OpenTimelineIO>.
