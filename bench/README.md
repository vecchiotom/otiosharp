# Benchmarks

Compares OtioSharp with the Python `opentimelineio` package on the same inputs and operations.

| Operation | OtioSharp | Python |
|---|---|---|
| Read `.otio` | `OtioObject.ReadFile` | `adapters.read_from_file` |
| Write `.otio` | `ToJson` and `File.WriteAllText` | `adapters.write_to_file` |
| Walk all clips | `FindClips`, then `Name` and `SourceRange` of each clip | `find_clips`, then `name` and `source_range` |
| Read EDL | `Cmx3600.ReadFile`, rate 24 | `read_from_file` with `cmx_3600`, rate 24 |
| Write EDL | `Cmx3600.Write`, Avid style | `write_to_file` with `cmx_3600` |

Write operations time the write of an already loaded timeline. Reads include parsing the file.

## Run it

Needs the native library in `runtimes/<rid>/native/` (build it as in `.github/workflows/ci.yml`), the .NET SDK from `global.json` and Python 3.12.

    python3 -m venv bench/.venv
    bench/.venv/bin/pip install -r bench/python/requirements.txt
    python3 bench/generate_inputs.py --out bench/inputs
    export BENCH_INPUTS="$PWD/bench/inputs"
    dotnet build bench/OtioSharp.Benchmarks -c Release -p:MinVerSkip=true
    dotnet bench/OtioSharp.Benchmarks/bin/Release/net10.0/OtioSharp.Benchmarks.dll --filter '*' --artifacts bench/results/bdn
    bench/.venv/bin/python bench/python/bench.py --inputs "$BENCH_INPUTS" -o bench/results/pyperf_raw.json --summary bench/results/python_results.json
    dotnet bench/OtioSharp.Benchmarks/bin/Release/net10.0/OtioSharp.Benchmarks.dll rss --out bench/results/rss_csharp.json
    bench/.venv/bin/python bench/python/bench.py rss --inputs "$BENCH_INPUTS" --out bench/results/python_rss.json
    python3 bench/compare.py \
      --csharp bench/results/bdn/results/OtioSharp.Benchmarks.TimelineBenchmarks-report-full.json \
      --python bench/results/python_results.json \
      --csharp-rss bench/results/rss_csharp.json \
      --python-rss bench/results/python_rss.json

Set `BENCH_SIZES` (for example `10`) to restrict the sizes; the 50,000 clip run takes a long time and is meant for CI. The `bench` workflow does all of this on GitHub-hosted runners and puts the environment and the table in the job summary; start it from the Actions tab or with `gh workflow run bench.yml`.

## Inputs

`bench/generate_inputs.py` is deterministic (seeded, standard library only) and writes `timeline_N.otio` and `timeline_N.edl` for each size N, where N is the total clip count split between one video and one audio track. The inputs are generated, not committed. The functions `build_otio` and `build_edl` can be imported by other tools.

## Memory

Peak memory is the growth in resident set size of a fresh process while one operation runs, measured the same way on both sides and including native memory. BenchmarkDotNet's managed allocation per operation is shown as well and does not include native memory.

## Notes

Numbers vary by runner and by load. Compare rows from one run.
