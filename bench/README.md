# Benchmarks

Compares OtioSharp with the Python `opentimelineio` package on the same inputs and operations.

| Operation | OtioSharp | Python |
|---|---|---|
| Read `.otio` | `OtioObject.ReadFile` | `adapters.read_from_file` |
| Write `.otio` | `WriteFile` | `adapters.write_to_file` |
| Walk all clips | `FindClips`, then `Name` and `SourceRange` of each clip | `find_clips`, then `name` and `source_range` |
| Read EDL | `Cmx3600.ReadFile`, rate 24 | `read_from_file` with `cmx_3600`, rate 24 |
| Write EDL | `Cmx3600.WriteFile`, Avid style | `write_to_file` with `cmx_3600` |

Write operations time the write of an already loaded timeline to a file on both sides. Reads include parsing the file.

The two read rows do not do equal work. `OtioObject.ReadFile` includes the read-limit guard: the size limit, a UTF-8 and NUL check, the nesting depth scan, and the native pre-scan that enforces the object, value and work limits before parsing. Python's `read_from_file` has no such guard and only parses. Compare the read rows with that in mind: the OtioSharp number pays for the protection against hostile input.

## Run it

Needs the native library in `runtimes/<rid>/native/` (build it as in `.github/workflows/ci.yml`), the .NET SDK from `global.json` and Python 3.12.

    python3 -m venv bench/.venv
    bench/.venv/bin/pip install --require-hashes -r bench/python/requirements.txt
    python3 bench/generate_inputs.py --out bench/inputs
    export BENCH_INPUTS="$PWD/bench/inputs"
    dotnet build bench/OtioSharp.Benchmarks -c Release -p:MinVerSkip=true
    dotnet bench/OtioSharp.Benchmarks/bin/Release/net10.0/OtioSharp.Benchmarks.dll --filter '*' --artifacts bench/results/bdn
    bench/.venv/bin/python bench/python/bench.py --inputs "$BENCH_INPUTS" -o bench/results/pyperf_raw.json --summary bench/results/python_results.json
    dotnet bench/OtioSharp.Benchmarks/bin/Release/net10.0/OtioSharp.Benchmarks.dll rss --out bench/results/rss_csharp.json
    bench/.venv/bin/python bench/python/bench.py rss --inputs "$BENCH_INPUTS" --out bench/results/python_rss.json
    dotnet bench/OtioSharp.Benchmarks/bin/Release/net10.0/OtioSharp.Benchmarks.dll parity --out bench/results/parity_csharp.json
    bench/.venv/bin/python bench/python/bench.py parity --inputs "$BENCH_INPUTS" --out bench/results/parity_python.json
    python3 bench/compare.py \
      --inputs "$BENCH_INPUTS" \
      --csharp-parity bench/results/parity_csharp.json \
      --python-parity bench/results/parity_python.json \
      --csharp bench/results/bdn/results/OtioSharp.Benchmarks.TimelineBenchmarks-report-full.json \
      --python bench/results/python_results.json \
      --csharp-rss bench/results/rss_csharp.json \
      --python-rss bench/results/python_rss.json

Set `BENCH_SIZES` (for example `10`) to restrict the sizes; the 50,000 clip run takes a long time and is meant for CI. The `bench` workflow does all of this on GitHub-hosted runners and puts the environment and the table in the job summary; start it from the Actions tab or with `gh workflow run bench.yml`.

## Inputs

`bench/generate_inputs.py` is deterministic (seeded, standard library only) and writes `timeline_N.otio` and `timeline_N.edl` for each size N, where N is the total clip count split between one video and one audio track. The inputs are generated, not committed. The functions `build_otio` and `build_edl` can be imported by other tools.

## Read limit

The default 64 MiB read limit refuses the 50,000-clip `.otio` file, so the benchmark raises it: every read of a generated input passes explicit options derived from `OtioReadOptions.Default` and `Cmx3600ReadOptions` with `MaxBytes` set to 512 MiB. Only the size limit is raised; the depth, object, value and work limits stay at their defaults. The table reports the size of each input file.

## Python run time

The 50,000-clip size dominates the Python timing, so the workflow runs it with 6 pyperf worker processes (`--large-from 50000 --large-processes 6`) instead of the default 20. Warm-up, values per process and loop calibration are unchanged, so the method is the same with fewer samples; the `samples` field of `python_results.json` gives the count per row.

## Memory

Peak memory is the growth in resident set size of a fresh process while one operation runs, measured the same way on both sides and including native memory. Before the peak counter is reset, each process warms its runtime for every operation, reads included: Python imports `opentimelineio` and the EDL adapter, and .NET loads the native library and JIT-compiles the code paths, by running all five operations three times on the smallest input. A row can therefore show no measurable growth at small sizes. Each row is a single measurement. The write `.otio` row measures `WriteFile`, which streams the document, so its native memory no longer grows with the document size. BenchmarkDotNet's managed allocation per operation is shown as well and does not include native memory.

## Checks

Both sides read every input and report the clip count and a checksum (the sum of clip name lengths and clip source-range durations in frames). `compare.py` exits non-zero on a mismatch, and when a row exists on only one side; the table then lists the problem. Two timings are called equal when their interquartile ranges overlap, otherwise the lower median wins.

## Requirements

`bench/python/requirements.in` lists the pinned packages; `bench/python/requirements.txt` is generated from it with hashes:

    uv pip compile bench/python/requirements.in --generate-hashes --universal --python-version 3.12 -o bench/python/requirements.txt

## Notes

Numbers vary by runner and by load. Compare rows from one run.
