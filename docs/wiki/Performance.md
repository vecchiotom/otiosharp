# Performance

Numbers are added after the first benchmark run. This page has none yet.

## Method

The `bench` workflow runs the same five operations on the same generated inputs with OtioSharp and with the Python `opentimelineio` package, on a GitHub Actions runner, and publishes a table of medians and memory per operation and size.

- Operations: read `.otio`, write `.otio`, walk all clips (name and source range of each clip), read EDL, write EDL.
- Sizes: 10, 1,000 and 50,000 clips, one video track and one audio track, with a few markers and transitions.
- OtioSharp: BenchmarkDotNet with the memory diagnoser, on the `OtioSharp` and `OtioSharp.Adapters.Cmx3600` projects.
- Python: `opentimelineio` 0.18.1 and `otio-cmx3600-adapter` 1.0.0, timed with pyperf.
- Memory: peak resident memory growth of a fresh process per operation, which includes native memory on both sides.

The default 64 MiB read limit refuses the 50,000-clip file, so the benchmark raises `MaxBytes`; the other limits are left at their defaults, which read this file; real inputs of this size need `MaxBytes` raised. The 50,000-clip Python timing uses fewer worker processes than the other sizes to keep the run short; the method is otherwise the same.

The read rows compare unequal work. OtioSharp's read includes the read-limit guard (size, nesting depth, object, value and work limits, checked before the document is parsed) and Python's `read_from_file` does not have one. The OtioSharp read reads the input once into a single buffer, checks it there and hands that same buffer to the native parser; the guard still costs time and memory that Python does not spend.

Numbers vary by runner, so compare rows within one run.

## Environment of the run

| Field | Value |
|---|---|
| Runner | to be filled from the run |
| OS | to be filled from the run |
| CPU model | to be filled from the run |
| Cores | to be filled from the run |
| RAM | to be filled from the run |
| .NET SDK | to be filled from the run |
| Python | to be filled from the run |
| opentimelineio | to be filled from the run |
| BenchmarkDotNet | to be filled from the run |

## Results

To be added after the first benchmark run.

## Reproduce

See `bench/README.md` in the repository.
