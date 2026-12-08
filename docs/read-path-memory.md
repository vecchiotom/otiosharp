# Where the read path's memory goes

This page answers one question with measurements: at 50,000 clips, `OtioObject.ReadFile` peaked
at about 385 MiB of resident memory growth, while the Python `opentimelineio` read peaks at
about 222 MiB. Where did the 385 MiB go? The fix that removes one of the two document copies is
at the end; the measurements before and after are both here.

Short answer: the OTIO object graph is 232 MiB and both libraries build it. The rest of the
OtioSharp peak is two extra complete copies of the 76.7 MiB document:

| Part | MiB | Shared with Python? |
|---|---:|---|
| OTIO object graph built by the C++ core | 232.4 | yes (Python's 222.6 MiB total is the same graph) |
| `std::string` copy made inside the shim | 77.1 | no |
| managed `byte[]` held by `OtioObject.ReadFile` | 76.7 | no |
| GC and measurement overhead | ~1-3 | no |
| **Peak (measured)** | **~384-385** | |

So the biggest contributor to the total is the object graph (232 MiB), but that is the shared
core and is not removable here. The whole gap to Python is the two document copies:
154 MiB, 40% of the peak, 95% of the 162 MiB gap. That is the part a fix can remove.

## What the benchmark measures

`results.md` produced by CI run 48147945745 (artifact `bench-linux-x64`; the file lives in
`bench/results/` during the run and is uploaded at the artifact root), 50,000 clips,
80,467,566-byte input:

| Operation | OtioSharp median | Python median | OtioSharp peak RSS growth | Python peak RSS growth |
|---|---:|---:|---:|---:|
| Read `.otio` | 1.216 s | 894.694 ms | 385.2 MiB | 222.6 MiB |

Peak RSS growth is the rise in resident set size of a fresh process while the operation runs
once, including native memory, after a warm-up that runs every operation three times on the
smallest input. Managed allocation per operation is reported by BenchmarkDotNet.

## Method

- Machine: AMD Ryzen 9 5950X, 16 cores / 32 threads, 76 GiB RAM, Linux 7.0, .NET SDK 10.0.400.
  The host was moderately loaded (load average 3.5 to 5.2 during these runs); compare rows from
  one session, not absolute values across sessions.
- Input: `bench/generate_inputs.py --sizes 10,1000,50000`; `timeline_50000.otio` is 80,467,566
  bytes (76.74 MiB).
- Header row and the official numbers: the CI artifact `bench-linux-x64` of run 48147945745.
- Fresh-process RSS: `rss --one read_otio 50000` (five runs).
- Time and managed allocation: `BENCH_INPUTS=$PWD/bench/inputs BENCH_SIZES=50000 dotnet
  bench/OtioSharp.Benchmarks/bin/Release/net10.0/OtioSharp.Benchmarks.dll --filter '*ReadOtio*'`.
- Attribution: `bench/study/read-memory-probe.cpp`, compiled against the same core static
  libraries, in two modes:
  - `file`: `SerializableObject::from_json_file(path)` — the streaming path, no document string
    (this is what Python's `adapters.read_from_file` does; it calls
    `core.deserialize_json_from_file`, which parses through a RapidJSON `FileReadStream` with a
    64 KiB buffer).
  - `string`: read the file into one `std::string`, then `SerializableObject::from_json_string` —
    one document string held during the parse, which is what the OtioSharp shim does.
  Each mode reports `VmRSS` and `VmHWM` from `/proc/self/status` after each phase; the build and
  run commands are in the probe's header.

Probe results at 50,000 clips (three runs each, identical within 0.1 MiB):

| Phase (`file` mode, streaming) | RSS growth |
|---|---:|
| after `from_json_file` | 232.4 MiB |

| Phase (`string` mode) | RSS growth |
|---|---:|
| after reading the file into one `std::string` | 77.1 MiB |
| after `from_json_string` (document + graph) | 309.2 MiB |
| after freeing the document string | 232.4 MiB |

So the graph alone is 232.4 MiB, one document string adds 77.1 MiB, and the probe's string mode
peaks at 309.2 MiB. The probe's streaming mode (232.4 MiB) is the same object graph as Python's
222.6 MiB read; the roughly 10 MiB difference is allocator and process variance, not a different
graph.

OtioSharp peaks at 384.2 MiB on the same machine (five fresh-process runs:
401,936,384 to 402,939,904 bytes), and BenchmarkDotNet reports 76.74 MB of managed allocation
per read — exactly the size of the input file. That is the managed `byte[]`. The arithmetic is
then complete: 309.2 (string-mode probe) + 76.7 (managed buffer) = 385.9 MiB against a measured
384.2 MiB; the 1.7 MiB difference is allocator and measurement variance.

## The two copies in the code

The read path before this change (after PR #28, `perf-read-0.2`) is one managed read pass:

1. `OtioObject.ReadFile` (`src/OtioSharp/OtioObject.cs:67`) opens a `FileStream` and calls
   `ReadCheckedBuffer`.
2. `OtioReadOptions.ReadChecked` (`src/OtioSharp/OtioReadOptions.cs:162`) calls `ReadBounded`
   (`:180`), which allocates one exact-size managed `byte[]` for a `FileStream` (the file length
   is trusted up to `MaxBytes + 1`), reads the file into it, seals the exact size
   (`:231`) and validates UTF-8, NUL and nesting depth over that span.
3. `ReadCheckedBuffer` (`OtioObject.cs:103`) pins that `byte[]` and calls
   `NativeMethods.ReadStringLimited` (`src/OtioSharp/NativeMethods.cs:77`).
4. The shim's `read_string_with` (`native/otio_c/src/otio_c.cpp:133`) runs `within_read_limits`
   on it (`:149`, the pre-scan that enforces object, value, work, depth and reference limits),
   then calls `otio::SerializableObject::from_json_string(utf8_json, &status)` (`:152`).
5. That overload takes `std::string const&` (`native/OpenTimelineIO/src/opentimelineio/
   serializableObject.cpp:144`), so passing a `const char*` constructs a `std::string` copy of
   the whole document (77.1 MiB); the subsequent `deserialize_json_from_string` takes
   `std::string const&` too (`.../deserialization.cpp:877`).

The managed `byte[]` and that `std::string` are both alive for the whole parse, so the peak pays
for both. Neither exists in the Python read: `adapters.read_from_file` passes the file name to
the streaming deserialiser and never builds a document string.

## What it is not

- **The GC.** Managed allocation per read was 76.74 MB, which is exactly the document buffer
  (it is 1.46 KB after the fix), so there was no other large managed allocation for the GC to
  collect. This page attributes the managed part to the buffer itself.
- **The read-limit guard's working memory.** `scan_read_limits`
  (`native/otio_c/src/otio_internal.h:185`) uses fixed-size flag arrays and a 16-byte key buffer
  on the stack; nothing it uses scales with the document size.
- **Lazy wrappers.** `ReadFile` wraps only the root object after the parse (`OtioObject.Wrap`).
  Wrappers for clips are created on access (`FindClips`), not during the read.
- **The write path.** `WriteFile` streams and peaks at 656 KiB at 50,000 clips in the same CI run,
  so it is not involved.

## Options, ranked

Gains are measured unless marked as estimates. "Contained" means an additive ABI or internal
change with no public API change and the same limits and error codes.

| # | Option | Gain at 50,000 | Risk / effort | Status |
|---|---|---|---:|---|
| A | **One native document buffer.** Read and validate into one `std::string` owned by the shim, then parse from that lvalue (no copy). Removes the managed `byte[]`. | −76.7 MiB peak (385 → ~306-308), allocated/op 76.74 MB → 1.46 KB; time unchanged within noise (the native buffer's zero-fill offsets the removed copy) | Low. Additive C ABI (`alloc`/`data`/`capacity`/`resize`/`parse`/`free`); same managed checks over the unmanaged span; free on every path. Security review of the new handle. | **Implemented** (see below) |
| B | **Zero document buffer for `ReadFile`.** Scan the file in an incremental pass, then let the core stream-parse it (`deserialize_json_from_file`), as Python does. | −77 MiB more (309 → ~232, Python parity) | Medium/high. Needs an incremental limit scanner (security-critical) and reads the file twice; a file rewritten between the scan and the parse makes the two passes disagree, which the current single-read guard cannot happen. Estimate: +40 to 80 ms read time. | Not started |
| C | Parse from `(pointer, length)` without any `std::string`, by adding a `const char*`/`std::string_view` overload in the core. | −77 MiB more if combined with the managed buffer being the only one | Medium. Core change: a patch to the pinned submodule (or a new decoder copy in the shim); parity and upstream maintenance. | Not started |
| D | Managed JSON reader building the OTIO model directly. | — | High. Must replicate schema upgrade/downgrade, unknown schemas, references and error messages; the model is native-backed, so setters still cross P/Invoke. Rejected in the earlier study. | Rejected |

B and C are mutually exclusive ways to reach ~232 MiB; B trades memory for a second file read
and a race the current guard does not have, C trades an upstream patch for a clean one-pass path.

## The fix that shipped (option A)

The read path now reads and validates the document into memory owned by the native shim and
parses from it directly, so exactly one document buffer exists. The managed side keeps every
check it had (size, UTF-8, NUL, depth) over a span into that buffer, and the shim keeps the
pre-scan and every limit. No public API changed and no error code or message changed. The native
library has six new functions (`otio_document_alloc`, `otio_document_data`,
`otio_document_capacity`, `otio_document_resize`, `otio_document_parse`, `otio_document_free`);
`otio_document_parse` takes ownership and frees the buffer on every path. The one deliberate
exception preserved from the old entry points: for `ReadString` an embedded NUL still ends the
text, and the pre-scan stops there exactly as the old `strlen`-based path did, so a valid prefix
followed by anything after a NUL is accepted as before.

Measured after on the same machine and input (five fresh processes per session, two sessions;
`rss --one read_otio 50000` and BenchmarkDotNet as above):

| Measurement | Before | After |
|---|---:|---:|
| Peak RSS growth, 50,000 clips | 401,936,384 to 402,939,904 bytes (383.3 to 384.3 MiB) | 318,087,168 to 323,198,976 bytes (303.4 to 308.2 MiB) |
| Peak RSS growth, 1,000 clips | 7.7 MiB (CI run above) | 5,185,536 to 6,033,408 bytes (4.94 to 5.75 MiB) |
| BenchmarkDotNet read mean, 50,000 clips | 1.131 s | 1.112, 1.149 and 1.178 s in three runs |
| BenchmarkDotNet managed allocation per read | 76.74 MB | 1.44 to 1.46 KB |

The peak is now the object graph (232.4 MiB) plus the one native document buffer (77.1 MiB),
which is the probe's string mode (309.2 MiB) within allocator variance. The remaining 77 MiB over
Python is the single buffer the read-limit guard needs before parsing; option B in the table is
the only way to remove it with the core as pinned.

No read-time gain is claimed: the after runs (1.112 to 1.178 s) straddle the before run (1.131 s),
so the difference is within the spread across runs. The native buffer's zero-fill offsets the copy
the change removes; the point of the change is the 75 to 80 MiB of peak memory.

`dotnet test tests/OtioSharp.Tests -f net10.0 -c Release`: 355 passed, 0 failed. The read-limit
and parity suites, including the differential test against the old reader, stay in place.

