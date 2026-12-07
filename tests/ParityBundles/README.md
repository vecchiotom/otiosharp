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

21 cases, each run by `ParityTests`:

- Write `.otioz` and `.otiod` with the default policy, with `MissingIfNotFile` and with `AllMissing`
  (12 cases of entries, content, version file and media bytes).
- Errors: an `http` URL and a missing file under `ErrorIfNotFile`, and a name collision, for both
  formats (`NotAFileOnDisk` and `OTIOError` map to `NotAFileOnDiskException` and
  `BundleNameCollisionException`).
- `dryrun` size.
- Read an `.otiod` with relative and with absolute media references, read an `.otiod` whose directory
  name holds a space, `#`, a non-ASCII character and `%41` (`read.otiod.absolute_awkward_name`), and
  read the archive the Python adapter wrote.

## How the tests compare

- Entry names are compared as lists: the same names in the same order for archives, the same sorted set
  for directories. Media bytes must equal the fixture, `version.txt` must read `1.0.0`.
- `content.otio` is parsed and compared with `is_equivalent_to` against the oracle's file, so every
  field is covered.
- Errors: the Python error type must map to a named C# exception.

- Absolute read URLs: the oracle's `file:` URL of the awkward directory name is recorded as
  `bundle_url_tail`. Python writes the name raw; OtioSharp escapes only `%`, `?` and `#`. The test checks
  that unescaping the C# tail gives the Python tail, that no raw `#` remains, and that every media URL
  starts with the C# URL of the bundle directory. The oracle also records the URL form (`file://{path}`); on non-Windows systems the test
  checks the C# URL unescapes to that form with the real directory path. On Windows the form differs by
  design (drive letter and separators), so only the tail is compared there.

## Known deviations

`deviation.*` cases record behavior where OtioSharp intentionally differs. There are two. Two different
paths with identical content and the same name make the Python adapter raise `OTIOError`; OtioSharp
stores the file once and the test checks the stored bytes and that every reference points at it. Two
files with identical content and different names (`identical_other_name`) are stored twice by Python
and once by OtioSharp; the test requires the single stored entry to be one of the two Python entries,
with the same bytes, and the written `content.otio` to be equivalent to the oracle's after both of its
media URLs are replaced by that entry. See "Differences from upstream" in `src/OtioSharp.Bundles/README.md`.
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
