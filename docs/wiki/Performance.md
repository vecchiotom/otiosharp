# Performance

Measured by the `bench` workflow on GitHub-hosted runners. The current results are from the run of 2026-12-08 on main at `7e1fb967a5f2c546ee47e45cc172fb3bf467fc8f`: https://github.com/vecchiotom/otiosharp/actions/runs/48097761288. Two earlier runs are kept below as labelled historical sections: run 48051135905 on `16b08332e37aac822d610d9230fd7c578b92a773` (before the read limits) and run 48075126089 on `ac6c2fd8f6e502aafd47b91f6b06488b6b604093` (after the single-buffer read path).

## Method

The workflow runs the same five operations on the same generated inputs with OtioSharp and with the Python `opentimelineio` package, and publishes a table of medians and memory per operation and size.

- Operations: read `.otio`, write `.otio`, walk all clips (name and source range of each clip), read EDL, write EDL.
- Sizes: 10, 1,000 and 50,000 clips, one video track and one audio track, with a few markers and transitions. The same cut is written as `.otio` and as CMX 3600 EDL.
- OtioSharp: BenchmarkDotNet with the memory diagnoser, on the `OtioSharp` and `OtioSharp.Adapters.Cmx3600` projects.
- Python: `opentimelineio` 0.18.1 and `otio-cmx3600-adapter` 1.0.0, timed with pyperf; the 50,000-clip size uses 6 worker processes instead of 20.
- Times are medians. Two rows are called equal when the interquartile ranges of the two timings overlap.
- Memory: peak resident-memory growth of a fresh process per operation, measured after a warm-up, including native memory on both sides. It is a single measurement per row. The managed allocation column is the .NET allocation reported by BenchmarkDotNet and does not include native memory.
- Writing `.otio`: in the current run both sides write the timeline to a file (`Timeline.WriteFile` and `write_to_file`). In the two earlier runs OtioSharp timed `ToJson` plus `File.WriteAllText` instead.
- Both sides read every input and reported the same clip count and checksum in all three runs (`problems` is empty in each `results.json`), so the same documents were measured; no row is missing.

The default 64 MiB read limit refuses the 50,000-clip file, so the benchmark raises `MaxBytes`; the other limits are left at their defaults, which read this file; real inputs of this size need `MaxBytes` raised. The 50,000-clip Python timing uses fewer worker processes than the other sizes to keep the run short; the method is otherwise the same.

The read rows compare unequal work. OtioSharp's read includes the read-limit guard (size, nesting depth, object, value and work limits, checked before the document is parsed) and Python's `read_from_file` does not have one. The OtioSharp read reads the input once into a single buffer owned by the native library, checks it there and parses from that same buffer in place; the guard still costs time and memory that Python does not spend. The measured attribution of the read peak is in `docs/read-path-memory.md` in the repository.

The numbers were measured on main at `7e1fb96`, which includes everything merged to main up to that commit: the 0.1.0-preview.3 read limits, the single-buffer read path, the FCPXML writer budgets and the native streaming `.otio` writer. The Write EDL rows come from a run before #32. EDL write memory dropped to about 18 MiB at 50,000 clips after #32 (measured locally; the CI benchmark will be refreshed). That figure holds on the direct path, which is every write except the Premiere style or a first track with transitions. Numbers vary by runner, so compare rows within one run.

## Results on ubuntu-24.04 (linux-x64)

| Field | Value |
|---|---|
| Runner | ubuntu-24.04 (linux-x64) |
| OS | Ubuntu 24.04.5 LTS, kernel 7.0.0-1018-aws |
| CPU | Intel(R) Xeon(R) 6975P-C |
| Cores | 4 |
| RAM | 15.3 GiB |
| .NET SDK | 10.0.404 |
| Python | Python 3.12.16 |
| opentimelineio | 0.18.1 |
| otio-cmx3600-adapter | 1.0.0 |
| BenchmarkDotNet | 0.15.8 |
| OtioSharp commit | `7e1fb967a5f2c546ee47e45cc172fb3bf467fc8f` |

| Operation | Clips | Input file | OtioSharp median | Python median | Faster | OtioSharp peak RSS growth | Python peak RSS growth | Lower memory | OtioSharp managed alloc/op |
|---|---:|---:|---:|---:|---|---:|---:|---|---:|
| Read .otio | 10 | 17.9 KiB | 211.6 us | 222.1 us | OtioSharp faster, 1.05x | 0 B | 4.0 KiB | OtioSharp lower (no measurable growth) | 18.5 KiB |
| Write .otio | 10 | 17.9 KiB | 299.6 us | 252.5 us | Python faster, 1.19x | 8.0 KiB | 4.0 KiB | Python lower, 2.00x | 680 B |
| Walk all clips | 10 | 17.9 KiB | 9.2 us | 12.6 us | OtioSharp faster, 1.37x | 0 B | 0 B | equal | 1.2 KiB |
| Read EDL | 10 | 1.1 KiB | 108.4 us | 674.9 us | OtioSharp faster, 6.23x | 0 B | 0 B | equal | 122.8 KiB |
| Write EDL | 10 | 1.1 KiB | 287.8 us | 616.9 us | OtioSharp faster, 2.14x | 0 B | 0 B | equal | 51.0 KiB |
| Read .otio | 1000 | 1.5 MiB | 18.573 ms | 13.972 ms | Python faster, 1.33x | 7.6 MiB | 4.4 MiB | Python lower, 1.71x | 1.5 MiB |
| Write .otio | 1000 | 1.5 MiB | 11.262 ms | 15.597 ms | OtioSharp faster, 1.38x | 64.0 KiB | 8.0 KiB | Python lower, 8.00x | 682 B |
| Walk all clips | 1000 | 1.5 MiB | 1.104 ms | 1.118 ms | equal (spreads overlap) | 8.0 KiB | 96.0 KiB | OtioSharp lower, 12.00x | 109.5 KiB |
| Read EDL | 1000 | 102.9 KiB | 9.321 ms | 45.674 ms | OtioSharp faster, 4.90x | 4.2 MiB | 1.8 MiB | Python lower, 2.29x | 3.8 MiB |
| Write EDL | 1000 | 102.9 KiB | 20.461 ms | 47.659 ms | OtioSharp faster, 2.33x | 3.7 MiB | 516.0 KiB | Python lower, 7.43x | 2.3 MiB |
| Read .otio | 50000 | 76.7 MiB | 1.241 s | 911.313 ms | Python faster, 1.36x | 385.3 MiB | 222.6 MiB | Python lower, 1.73x | 76.7 MiB |
| Write .otio | 50000 | 76.7 MiB | 556.476 ms | 826.195 ms | OtioSharp faster, 1.48x | 660.0 KiB | 396.0 KiB | Python lower, 1.67x | 824 B |
| Walk all clips | 50000 | 76.7 MiB | 58.624 ms | 76.359 ms | OtioSharp faster, 1.30x | 5.4 MiB | 5.9 MiB | OtioSharp lower, 1.08x | 5.3 MiB |
| Read EDL | 50000 | 5.1 MiB | 511.254 ms | 13.365 s | OtioSharp faster, 26.14x | 171.4 MiB | 87.1 MiB | Python lower, 1.97x | 196.6 MiB |
| Write EDL | 50000 | 5.1 MiB | 1.368 s | 4.807 s | OtioSharp faster, 3.51x | 197.5 MiB | 34.6 MiB | Python lower, 5.70x | 112.6 MiB |

Rows where OtioSharp is faster: 11 of 15. Rows where Python is faster: 3. Rows that are equal (interquartile ranges overlap): 1.

## Results on ubuntu-24.04-arm (linux-arm64)

| Field | Value |
|---|---|
| Runner | ubuntu-24.04-arm (linux-arm64) |
| OS | Ubuntu 24.04.5 LTS, kernel 7.0.0-1020-azure |
| CPU | Neoverse-N2 |
| Cores | 4 |
| RAM | 15.6 GiB |
| .NET SDK | 10.0.404 |
| Python | Python 3.12.16 |
| opentimelineio | 0.18.1 |
| otio-cmx3600-adapter | 1.0.0 |
| BenchmarkDotNet | 0.15.8 |
| OtioSharp commit | `7e1fb967a5f2c546ee47e45cc172fb3bf467fc8f` |

| Operation | Clips | Input file | OtioSharp median | Python median | Faster | OtioSharp peak RSS growth | Python peak RSS growth | Lower memory | OtioSharp managed alloc/op |
|---|---:|---:|---:|---:|---|---:|---:|---|---:|
| Read .otio | 10 | 17.9 KiB | 252.2 us | 324.4 us | OtioSharp faster, 1.29x | 0 B | 4.0 KiB | OtioSharp lower (no measurable growth) | 18.5 KiB |
| Write .otio | 10 | 17.9 KiB | 492.6 us | 511.6 us | OtioSharp faster, 1.04x | 8.0 KiB | 0 B | Python lower (no measurable growth) | 680 B |
| Walk all clips | 10 | 17.9 KiB | 19.8 us | 19.9 us | equal (spreads overlap) | 0 B | 0 B | equal | 1.2 KiB |
| Read EDL | 10 | 1.1 KiB | 152.6 us | 975.7 us | OtioSharp faster, 6.39x | 0 B | 0 B | equal | 122.8 KiB |
| Write EDL | 10 | 1.1 KiB | 524.2 us | 1.102 ms | OtioSharp faster, 2.10x | 0 B | 0 B | equal | 51.0 KiB |
| Read .otio | 1000 | 1.5 MiB | 21.454 ms | 18.272 ms | Python faster, 1.17x | 7.8 MiB | 4.4 MiB | Python lower, 1.77x | 1.5 MiB |
| Write .otio | 1000 | 1.5 MiB | 9.142 ms | 22.700 ms | OtioSharp faster, 2.48x | 64.0 KiB | 0 B | Python lower (no measurable growth) | 684 B |
| Walk all clips | 1000 | 1.5 MiB | 1.335 ms | 1.896 ms | OtioSharp faster, 1.42x | 8.0 KiB | 96.0 KiB | OtioSharp lower, 12.00x | 109.5 KiB |
| Read EDL | 1000 | 102.9 KiB | 12.707 ms | 62.320 ms | OtioSharp faster, 4.90x | 4.2 MiB | 1.9 MiB | Python lower, 2.28x | 3.8 MiB |
| Write EDL | 1000 | 102.9 KiB | 25.641 ms | 71.836 ms | OtioSharp faster, 2.80x | 3.7 MiB | 516.0 KiB | Python lower, 7.43x | 2.3 MiB |
| Read .otio | 50000 | 76.7 MiB | 1.399 s | 995.189 ms | Python faster, 1.41x | 385.5 MiB | 221.1 MiB | Python lower, 1.74x | 76.7 MiB |
| Write .otio | 50000 | 76.7 MiB | 745.788 ms | 1.326 s | OtioSharp faster, 1.78x | 740.0 KiB | 396.0 KiB | Python lower, 1.87x | 904 B |
| Walk all clips | 50000 | 76.7 MiB | 74.203 ms | 110.758 ms | OtioSharp faster, 1.49x | 5.9 MiB | 6.0 MiB | OtioSharp lower, 1.01x | 5.3 MiB |
| Read EDL | 50000 | 5.1 MiB | 658.467 ms | 5.058 s | OtioSharp faster, 7.68x | 157.4 MiB | 88.9 MiB | Python lower, 1.77x | 196.6 MiB |
| Write EDL | 50000 | 5.1 MiB | 1.272 s | 7.867 s | OtioSharp faster, 6.18x | 197.9 MiB | 34.7 MiB | Python lower, 5.70x | 112.6 MiB |

Rows where OtioSharp is faster: 12 of 15. Rows where Python is faster: 2. Rows that are equal (interquartile ranges overlap): 1.

## Memory that is still higher than Python's

In the current run, at 50,000 clips:

- x64: OtioSharp peak memory growth is still higher than Python's for read .otio 385.3 MiB against 222.6 MiB; read edl 171.4 MiB against 87.1 MiB; write edl 197.5 MiB against 34.6 MiB; write .otio 660.0 KiB against 396.0 KiB.
- arm64: OtioSharp peak memory growth is still higher than Python's for read .otio 385.5 MiB against 221.1 MiB; read edl 157.4 MiB against 88.9 MiB; write edl 197.9 MiB against 34.7 MiB; write .otio 740.0 KiB against 396.0 KiB.

These are still higher than Python's and are tracked for 0.2.

## Write .otio before and after the native streaming writer

Values at 50,000 clips, copied by script from the `results.json` of run 48075126089 (before) and run 48097761288 (after).

| Runner | Run | OtioSharp time | Python time | Faster | OtioSharp peak RSS growth | Python peak RSS growth |
|---|---|---:|---:|---|---:|---:|
| x64 | before (ac6c2fd) | 592.887 ms | 1.331 s | OtioSharp faster, 2.24x | 358.1 MiB | 396.0 KiB |
| x64 | after (7e1fb96) | 556.476 ms | 826.195 ms | OtioSharp faster, 1.48x | 660.0 KiB | 396.0 KiB |
| arm64 | before (ac6c2fd) | 525.037 ms | 1.335 s | OtioSharp faster, 2.54x | 358.0 MiB | 396.0 KiB |
| arm64 | after (7e1fb96) | 745.788 ms | 1.326 s | OtioSharp faster, 1.78x | 740.0 KiB | 396.0 KiB |

## Read .otio across the three runs

Values copied by script from the `results.json` of the three runs.

| Runner | Clips | Run | OtioSharp time | Python time | Faster | OtioSharp peak RSS growth | Python peak RSS growth |
|---|---:|---|---:|---:|---|---:|---:|
| x64 | 1,000 | before the read limits (16b0833) | 19.353 ms | 13.842 ms | Python faster, 1.40x | 13.9 MiB | 4.4 MiB |
| x64 | 1,000 | single-buffer read (ac6c2fd) | 22.194 ms | 19.063 ms | Python faster, 1.16x | 7.7 MiB | 4.4 MiB |
| x64 | 1,000 | current (7e1fb96) | 18.573 ms | 13.972 ms | Python faster, 1.33x | 7.6 MiB | 4.4 MiB |
| x64 | 50,000 | before the read limits (16b0833) | 1.313 s | 898.868 ms | Python faster, 1.46x | 711.5 MiB | 222.6 MiB |
| x64 | 50,000 | single-buffer read (ac6c2fd) | 1.418 s | 1.236 s | Python faster, 1.15x | 385.2 MiB | 222.6 MiB |
| x64 | 50,000 | current (7e1fb96) | 1.241 s | 911.313 ms | Python faster, 1.36x | 385.3 MiB | 222.6 MiB |
| arm64 | 1,000 | before the read limits (16b0833) | 24.469 ms | 18.451 ms | Python faster, 1.33x | 13.6 MiB | 4.4 MiB |
| arm64 | 1,000 | single-buffer read (ac6c2fd) | 23.104 ms | 19.224 ms | Python faster, 1.20x | 7.7 MiB | 4.4 MiB |
| arm64 | 1,000 | current (7e1fb96) | 21.454 ms | 18.272 ms | Python faster, 1.17x | 7.8 MiB | 4.4 MiB |
| arm64 | 50,000 | before the read limits (16b0833) | 1.582 s | 1.005 s | Python faster, 1.57x | 711.4 MiB | 221.1 MiB |
| arm64 | 50,000 | single-buffer read (ac6c2fd) | 1.479 s | 1.014 s | Python faster, 1.46x | 385.4 MiB | 221.1 MiB |
| arm64 | 50,000 | current (7e1fb96) | 1.399 s | 995.189 ms | Python faster, 1.41x | 385.5 MiB | 221.1 MiB |

- x64, 1,000 clips: OtioSharp time over Python time is 1.40x, 1.16x and 1.33x; OtioSharp peak memory growth over Python's is 3.15x, 1.74x and 1.71x (before the read limits, after the single-buffer read, current).
- x64, 50,000 clips: OtioSharp time over Python time is 1.46x, 1.15x and 1.36x; OtioSharp peak memory growth over Python's is 3.20x, 1.73x and 1.73x (before the read limits, after the single-buffer read, current).
- arm64, 1,000 clips: OtioSharp time over Python time is 1.33x, 1.20x and 1.17x; OtioSharp peak memory growth over Python's is 3.10x, 1.76x and 1.77x (before the read limits, after the single-buffer read, current).
- arm64, 50,000 clips: OtioSharp time over Python time is 1.57x, 1.46x and 1.41x; OtioSharp peak memory growth over Python's is 3.22x, 1.74x and 1.74x (before the read limits, after the single-buffer read, current).

- x64: the runner CPU differs between runs (16b0833: Intel(R) Xeon(R) 6975P-C; ac6c2fd: AMD EPYC 7763 64-Core Processor; 7e1fb96: Intel(R) Xeon(R) 6975P-C), so compare the ratios inside each run, not absolute times across runs.

## Historical results after the single-buffer read path (run 48075126089)

Measured on `ac6c2fd8f6e502aafd47b91f6b06488b6b604093` ([workflow run](https://github.com/vecchiotom/otiosharp/actions/runs/48075126089)). Kept for comparison; the sections above are current.

### After the single-buffer read: ubuntu-24.04 (linux-x64)

| Field | Value |
|---|---|
| Runner | ubuntu-24.04 (linux-x64) |
| OS | Ubuntu 24.04.5 LTS, kernel 7.0.0-1020-azure |
| CPU | AMD EPYC 7763 64-Core Processor |
| Cores | 4 |
| RAM | 15.6 GiB |
| .NET SDK | 10.0.404 |
| Python | Python 3.12.16 |
| opentimelineio | 0.18.1 |
| otio-cmx3600-adapter | 1.0.0 |
| BenchmarkDotNet | 0.15.8 |
| OtioSharp commit | `ac6c2fd8f6e502aafd47b91f6b06488b6b604093` |

| Operation | Clips | Input file | OtioSharp median | Python median | Faster | OtioSharp peak RSS growth | Python peak RSS growth | Lower memory | OtioSharp managed alloc/op |
|---|---:|---:|---:|---:|---|---:|---:|---|---:|
| Read .otio | 10 | 17.9 KiB | 277.6 us | 369.7 us | OtioSharp faster, 1.33x | 0 B | 4.0 KiB | OtioSharp lower (no measurable growth) | 18.5 KiB |
| Write .otio | 10 | 17.9 KiB | 204.0 us | 556.2 us | OtioSharp faster, 2.73x | 36.0 KiB | 4.0 KiB | Python lower, 9.00x | 55.4 KiB |
| Walk all clips | 10 | 17.9 KiB | 16.3 us | 21.3 us | OtioSharp faster, 1.30x | 0 B | 4.0 KiB | OtioSharp lower (no measurable growth) | 1.2 KiB |
| Read EDL | 10 | 1.1 KiB | 170.5 us | 1.278 ms | OtioSharp faster, 7.50x | 0 B | 0 B | equal | 122.8 KiB |
| Write EDL | 10 | 1.1 KiB | 549.6 us | 1.107 ms | OtioSharp faster, 2.01x | 0 B | 0 B | equal | 61.0 KiB |
| Read .otio | 1000 | 1.5 MiB | 22.194 ms | 19.063 ms | Python faster, 1.16x | 7.7 MiB | 4.4 MiB | Python lower, 1.74x | 1.5 MiB |
| Write .otio | 1000 | 1.5 MiB | 7.297 ms | 25.521 ms | OtioSharp faster, 3.50x | 7.0 MiB | 8.0 KiB | Python lower, 900.00x | 4.8 MiB |
| Walk all clips | 1000 | 1.5 MiB | 1.256 ms | 2.007 ms | OtioSharp faster, 1.60x | 0 B | 96.0 KiB | OtioSharp lower (no measurable growth) | 109.5 KiB |
| Read EDL | 1000 | 102.9 KiB | 13.651 ms | 87.780 ms | OtioSharp faster, 6.43x | 4.1 MiB | 1.8 MiB | Python lower, 2.24x | 4.0 MiB |
| Write EDL | 1000 | 102.9 KiB | 26.586 ms | 69.794 ms | OtioSharp faster, 2.63x | 3.8 MiB | 516.0 KiB | Python lower, 7.47x | 3.1 MiB |
| Read .otio | 50000 | 76.7 MiB | 1.418 s | 1.236 s | Python faster, 1.15x | 385.2 MiB | 222.6 MiB | Python lower, 1.73x | 76.7 MiB |
| Write .otio | 50000 | 76.7 MiB | 592.887 ms | 1.331 s | OtioSharp faster, 2.24x | 358.1 MiB | 396.0 KiB | Python lower, 925.87x | 238.5 MiB |
| Walk all clips | 50000 | 76.7 MiB | 65.374 ms | 113.271 ms | OtioSharp faster, 1.73x | 5.3 MiB | 6.0 MiB | OtioSharp lower, 1.14x | 5.3 MiB |
| Read EDL | 50000 | 5.1 MiB | 702.183 ms | 5.484 s | OtioSharp faster, 7.81x | 111.1 MiB | 87.2 MiB | Python lower, 1.27x | 201.6 MiB |
| Write EDL | 50000 | 5.1 MiB | 1.686 s | 5.950 s | OtioSharp faster, 3.53x | 211.5 MiB | 34.5 MiB | Python lower, 6.13x | 153.7 MiB |

Rows where OtioSharp is faster: 13 of 15. Rows where Python is faster: 2. Rows that are equal (interquartile ranges overlap): 0.

### After the single-buffer read: ubuntu-24.04-arm (linux-arm64)

| Field | Value |
|---|---|
| Runner | ubuntu-24.04-arm (linux-arm64) |
| OS | Ubuntu 24.04.5 LTS, kernel 7.0.0-1020-azure |
| CPU | Neoverse-N2 |
| Cores | 4 |
| RAM | 15.6 GiB |
| .NET SDK | 10.0.404 |
| Python | Python 3.12.16 |
| opentimelineio | 0.18.1 |
| otio-cmx3600-adapter | 1.0.0 |
| BenchmarkDotNet | 0.15.8 |
| OtioSharp commit | `ac6c2fd8f6e502aafd47b91f6b06488b6b604093` |

| Operation | Clips | Input file | OtioSharp median | Python median | Faster | OtioSharp peak RSS growth | Python peak RSS growth | Lower memory | OtioSharp managed alloc/op |
|---|---:|---:|---:|---:|---|---:|---:|---|---:|
| Read .otio | 10 | 17.9 KiB | 244.2 us | 325.0 us | OtioSharp faster, 1.33x | 4.0 KiB | 4.0 KiB | equal | 18.5 KiB |
| Write .otio | 10 | 17.9 KiB | 209.1 us | 559.5 us | OtioSharp faster, 2.68x | 40.0 KiB | 0 B | Python lower (no measurable growth) | 55.4 KiB |
| Walk all clips | 10 | 17.9 KiB | 20.1 us | 19.9 us | equal (spreads overlap) | 4.0 KiB | 0 B | Python lower (no measurable growth) | 1.2 KiB |
| Read EDL | 10 | 1.1 KiB | 157.4 us | 992.3 us | OtioSharp faster, 6.30x | 4.0 KiB | 0 B | Python lower (no measurable growth) | 122.8 KiB |
| Write EDL | 10 | 1.1 KiB | 584.4 us | 1.135 ms | OtioSharp faster, 1.94x | 4.0 KiB | 0 B | Python lower (no measurable growth) | 61.0 KiB |
| Read .otio | 1000 | 1.5 MiB | 23.104 ms | 19.224 ms | Python faster, 1.20x | 7.7 MiB | 4.4 MiB | Python lower, 1.76x | 1.5 MiB |
| Write .otio | 1000 | 1.5 MiB | 7.225 ms | 24.118 ms | OtioSharp faster, 3.34x | 7.0 MiB | 0 B | Python lower (no measurable growth) | 4.8 MiB |
| Walk all clips | 1000 | 1.5 MiB | 1.340 ms | 1.895 ms | OtioSharp faster, 1.41x | 0 B | 92.0 KiB | OtioSharp lower (no measurable growth) | 109.5 KiB |
| Read EDL | 1000 | 102.9 KiB | 13.186 ms | 63.987 ms | OtioSharp faster, 4.85x | 4.1 MiB | 1.8 MiB | Python lower, 2.23x | 4.0 MiB |
| Write EDL | 1000 | 102.9 KiB | 35.008 ms | 72.700 ms | OtioSharp faster, 2.08x | 3.8 MiB | 516.0 KiB | Python lower, 7.47x | 3.1 MiB |
| Read .otio | 50000 | 76.7 MiB | 1.479 s | 1.014 s | Python faster, 1.46x | 385.4 MiB | 221.1 MiB | Python lower, 1.74x | 76.8 MiB |
| Write .otio | 50000 | 76.7 MiB | 525.037 ms | 1.335 s | OtioSharp faster, 2.54x | 358.0 MiB | 396.0 KiB | Python lower, 925.64x | 238.5 MiB |
| Walk all clips | 50000 | 76.7 MiB | 76.963 ms | 112.306 ms | OtioSharp faster, 1.46x | 5.8 MiB | 6.0 MiB | OtioSharp lower, 1.04x | 5.3 MiB |
| Read EDL | 50000 | 5.1 MiB | 677.311 ms | 5.062 s | OtioSharp faster, 7.47x | 159.5 MiB | 88.9 MiB | Python lower, 1.79x | 201.6 MiB |
| Write EDL | 50000 | 5.1 MiB | 1.692 s | 7.990 s | OtioSharp faster, 4.72x | 209.6 MiB | 34.7 MiB | Python lower, 6.03x | 153.7 MiB |

Rows where OtioSharp is faster: 12 of 15. Rows where Python is faster: 2. Rows that are equal (interquartile ranges overlap): 1.

## Historical results before the read limits (run 48051135905)

Measured on `16b08332e37aac822d610d9230fd7c578b92a773` ([workflow run](https://github.com/vecchiotom/otiosharp/actions/runs/48051135905)). Kept for comparison; the sections above are current.

### Before the read limits: ubuntu-24.04 (linux-x64)

| Field | Value |
|---|---|
| Runner | ubuntu-24.04 (linux-x64) |
| OS | Ubuntu 24.04.5 LTS, kernel 7.0.0-1018-aws |
| CPU | Intel(R) Xeon(R) 6975P-C |
| Cores | 4 |
| RAM | 15.3 GiB |
| .NET SDK | 10.0.404 |
| Python | Python 3.12.16 |
| opentimelineio | 0.18.1 |
| otio-cmx3600-adapter | 1.0.0 |
| BenchmarkDotNet | 0.15.8 |
| OtioSharp commit | `16b08332e37aac822d610d9230fd7c578b92a773` |

| Operation | Clips | Input file | OtioSharp median | Python median | Faster | OtioSharp peak RSS growth | Python peak RSS growth | Lower memory | OtioSharp managed alloc/op |
|---|---:|---:|---:|---:|---|---:|---:|---|---:|
| Read .otio | 10 | 17.9 KiB | 224.0 us | 221.1 us | equal (spreads overlap) | 28.0 KiB | 4.0 KiB | Python lower, 7.00x | 118.6 KiB |
| Write .otio | 10 | 17.9 KiB | 61.3 us | 245.0 us | OtioSharp faster, 4.00x | 92.0 KiB | 4.0 KiB | Python lower, 23.00x | 55.4 KiB |
| Walk all clips | 10 | 17.9 KiB | 9.5 us | 12.6 us | OtioSharp faster, 1.33x | 64.0 KiB | 0 B | Python lower (no measurable growth) | 1.2 KiB |
| Read EDL | 10 | 1.1 KiB | 150.3 us | 673.1 us | OtioSharp faster, 4.48x | 64.0 KiB | 0 B | Python lower (no measurable growth) | 129.3 KiB |
| Write EDL | 10 | 1.1 KiB | 265.3 us | 613.5 us | OtioSharp faster, 2.31x | 64.0 KiB | 0 B | Python lower (no measurable growth) | 35.3 KiB |
| Read .otio | 1000 | 1.5 MiB | 19.353 ms | 13.842 ms | Python faster, 1.40x | 13.9 MiB | 4.4 MiB | Python lower, 3.15x | 7.1 MiB |
| Write .otio | 1000 | 1.5 MiB | 5.064 ms | 15.510 ms | OtioSharp faster, 3.06x | 7.1 MiB | 8.0 KiB | Python lower, 909.00x | 4.8 MiB |
| Walk all clips | 1000 | 1.5 MiB | 876.7 us | 1.120 ms | OtioSharp faster, 1.28x | 192.0 KiB | 96.0 KiB | Python lower, 2.00x | 109.5 KiB |
| Read EDL | 1000 | 102.9 KiB | 10.372 ms | 45.474 ms | OtioSharp faster, 4.38x | 4.1 MiB | 1.8 MiB | Python lower, 2.26x | 4.1 MiB |
| Write EDL | 1000 | 102.9 KiB | 27.569 ms | 47.720 ms | OtioSharp faster, 1.73x | 3.8 MiB | 516.0 KiB | Python lower, 7.63x | 3.1 MiB |
| Read .otio | 50000 | 76.7 MiB | 1.313 s | 898.868 ms | Python faster, 1.46x | 711.5 MiB | 222.6 MiB | Python lower, 3.20x | 409.5 MiB |
| Write .otio | 50000 | 76.7 MiB | 486.429 ms | 820.058 ms | OtioSharp faster, 1.69x | 357.8 MiB | 400.0 KiB | Python lower, 916.00x | 238.5 MiB |
| Walk all clips | 50000 | 76.7 MiB | 43.871 ms | 72.403 ms | OtioSharp faster, 1.65x | 6.4 MiB | 5.9 MiB | Python lower, 1.09x | 5.3 MiB |
| Read EDL | 50000 | 5.1 MiB | 598.322 ms | 13.337 s | OtioSharp faster, 22.29x | 196.3 MiB | 87.2 MiB | Python lower, 2.25x | 208.5 MiB |
| Write EDL | 50000 | 5.1 MiB | 4.853 s | 4.739 s | Python faster, 1.02x | 199.7 MiB | 34.6 MiB | Python lower, 5.77x | 152.8 MiB |

Rows where OtioSharp is faster: 11 of 15. Rows where Python is faster: 3. Rows that are equal (interquartile ranges overlap): 1.

### Before the read limits: ubuntu-24.04-arm (linux-arm64)

| Field | Value |
|---|---|
| Runner | ubuntu-24.04-arm (linux-arm64) |
| OS | Ubuntu 24.04.5 LTS, kernel 7.0.0-1020-azure |
| CPU | Neoverse-N2 |
| Cores | 4 |
| RAM | 15.6 GiB |
| .NET SDK | 10.0.404 |
| Python | Python 3.12.16 |
| opentimelineio | 0.18.1 |
| otio-cmx3600-adapter | 1.0.0 |
| BenchmarkDotNet | 0.15.8 |
| OtioSharp commit | `16b08332e37aac822d610d9230fd7c578b92a773` |

| Operation | Clips | Input file | OtioSharp median | Python median | Faster | OtioSharp peak RSS growth | Python peak RSS growth | Lower memory | OtioSharp managed alloc/op |
|---|---:|---:|---:|---:|---|---:|---:|---|---:|
| Read .otio | 10 | 17.9 KiB | 268.2 us | 323.5 us | OtioSharp faster, 1.21x | 8.0 KiB | 4.0 KiB | Python lower, 2.00x | 118.6 KiB |
| Write .otio | 10 | 17.9 KiB | 199.6 us | 513.5 us | OtioSharp faster, 2.57x | 52.0 KiB | 0 B | Python lower (no measurable growth) | 55.4 KiB |
| Walk all clips | 10 | 17.9 KiB | 13.8 us | 19.9 us | OtioSharp faster, 1.44x | 0 B | 0 B | equal | 1.2 KiB |
| Read EDL | 10 | 1.1 KiB | 221.4 us | 973.6 us | OtioSharp faster, 4.40x | 0 B | 0 B | equal | 129.3 KiB |
| Write EDL | 10 | 1.1 KiB | 487.4 us | 1.102 ms | OtioSharp faster, 2.26x | 0 B | 0 B | equal | 35.3 KiB |
| Read .otio | 1000 | 1.5 MiB | 24.469 ms | 18.451 ms | Python faster, 1.33x | 13.6 MiB | 4.4 MiB | Python lower, 3.10x | 7.1 MiB |
| Write .otio | 1000 | 1.5 MiB | 6.384 ms | 28.008 ms | OtioSharp faster, 4.39x | 7.0 MiB | 0 B | Python lower (no measurable growth) | 4.8 MiB |
| Walk all clips | 1000 | 1.5 MiB | 1.158 ms | 1.887 ms | OtioSharp faster, 1.63x | 128.0 KiB | 96.0 KiB | Python lower, 1.33x | 109.5 KiB |
| Read EDL | 1000 | 102.9 KiB | 14.870 ms | 62.366 ms | OtioSharp faster, 4.19x | 4.1 MiB | 1.8 MiB | Python lower, 2.20x | 4.1 MiB |
| Write EDL | 1000 | 102.9 KiB | 36.112 ms | 72.005 ms | OtioSharp faster, 1.99x | 3.7 MiB | 524.0 KiB | Python lower, 7.20x | 3.1 MiB |
| Read .otio | 50000 | 76.7 MiB | 1.582 s | 1.005 s | Python faster, 1.57x | 711.4 MiB | 221.1 MiB | Python lower, 3.22x | 409.5 MiB |
| Write .otio | 50000 | 76.7 MiB | 510.862 ms | 1.319 s | OtioSharp faster, 2.58x | 358.0 MiB | 396.0 KiB | Python lower, 925.84x | 238.5 MiB |
| Walk all clips | 50000 | 76.7 MiB | 59.792 ms | 109.361 ms | OtioSharp faster, 1.83x | 6.7 MiB | 6.0 MiB | Python lower, 1.12x | 5.3 MiB |
| Read EDL | 50000 | 5.1 MiB | 820.775 ms | 4.996 s | OtioSharp faster, 6.09x | 180.8 MiB | 88.9 MiB | Python lower, 2.03x | 208.5 MiB |
| Write EDL | 50000 | 5.1 MiB | 8.761 s | 7.873 s | Python faster, 1.11x | 207.2 MiB | 34.7 MiB | Python lower, 5.97x | 152.8 MiB |

Rows where OtioSharp is faster: 12 of 15. Rows where Python is faster: 3. Rows that are equal (interquartile ranges overlap): 0.

## Reproduce

See `bench/README.md` in the repository.
