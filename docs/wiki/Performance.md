# Performance

Measured by the `bench` workflow on GitHub-hosted runners, run of 2026-12-08: https://github.com/vecchiotom/otiosharp/actions/runs/48051135905.

## Method

The workflow runs the same five operations on the same generated inputs with OtioSharp and with the Python `opentimelineio` package, and publishes a table of medians and memory per operation and size.

- Operations: read `.otio`, write `.otio`, walk all clips (name and source range of each clip), read EDL, write EDL.
- Sizes: 10, 1,000 and 50,000 clips, one video track and one audio track, with a few markers and transitions. The same cut is written as `.otio` and as CMX 3600 EDL.
- OtioSharp: BenchmarkDotNet with the memory diagnoser, on the `OtioSharp` and `OtioSharp.Adapters.Cmx3600` projects.
- Python: `opentimelineio` 0.18.1 and `otio-cmx3600-adapter` 1.0.0, timed with pyperf; the 50,000-clip size uses 6 worker processes instead of 20.
- Times are medians. Two rows are called equal when the interquartile ranges of the two timings overlap.
- Memory: peak resident-memory growth of a fresh process per operation, measured after a warm-up, including native memory on both sides. It is a single measurement per row. The managed allocation column is the .NET allocation reported by BenchmarkDotNet and does not include native memory.
- OtioSharp's read includes the read-limit guard; Python's does not.
- Writing `.otio`: OtioSharp has no write-to-file call, so it times `ToJson` plus `File.WriteAllText`, while Python times `write_to_file`.
- Both sides read every input and reported the same clip count and checksum, so the same documents were measured; no row is missing.
- The default 64 MiB read limit refuses the 50,000-clip file, so the benchmark raises it; real inputs of this size need `MaxBytes` raised.

These numbers were measured on commit `16b0833`, before main added further read limits (such as `MaxObjects`) and writer budgets. They may differ now, and a rerun after preview.3 would refresh them. Numbers vary by runner, so compare rows within one run.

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
