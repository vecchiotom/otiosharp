# OtioSharp

[![OtioSharp on NuGet](https://img.shields.io/nuget/vpre/OtioSharp)](https://www.nuget.org/packages/OtioSharp)
[![OtioSharp.Adapters.Cmx3600 on NuGet](https://img.shields.io/nuget/vpre/OtioSharp.Adapters.Cmx3600)](https://www.nuget.org/packages/OtioSharp.Adapters.Cmx3600)
[![OtioSharp.Adapters.Fcpx on NuGet](https://img.shields.io/nuget/vpre/OtioSharp.Adapters.Fcpx)](https://www.nuget.org/packages/OtioSharp.Adapters.Fcpx)
[![OtioSharp.Bundles on NuGet](https://img.shields.io/nuget/vpre/OtioSharp.Bundles)](https://www.nuget.org/packages/OtioSharp.Bundles)
[![NuGet downloads of OtioSharp](https://img.shields.io/nuget/dt/OtioSharp)](https://www.nuget.org/packages/OtioSharp)
[![CI status](https://github.com/vecchiotom/otiosharp/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/vecchiotom/otiosharp/actions/workflows/ci.yml)
[![License: Apache-2.0](https://img.shields.io/github/license/vecchiotom/otiosharp)](https://github.com/vecchiotom/otiosharp/blob/main/LICENSE)

Unofficial .NET bindings for [OpenTimelineIO](https://github.com/AcademySoftwareFoundation/OpenTimelineIO) (OTIO).

OtioSharp wraps the official OpenTimelineIO C++ core through a small C ABI, so you can read, build
and write `.otio` timelines from C# with no Python at runtime and no extra native install.

OpenTimelineIO is a project of the Academy Software Foundation (ASWF) and is licensed under
Apache-2.0. OtioSharp is a community project and is not affiliated with or endorsed by ASWF or the
OpenTimelineIO project. See [`NOTICE`](https://github.com/vecchiotom/otiosharp/blob/main/NOTICE).

## Install

    dotnet add package OtioSharp --prerelease

`OtioSharp` depends on one native runtime package per platform (`OtioSharp.Native.<rid>`), so the
right library is restored automatically. Packages are currently published as `0.1.0-preview.N`.

| Package | Contents |
|---|---|
| `OtioSharp` | Object model and readers and writers for `.otio` |
| `OtioSharp.Native.<rid>` | Native library for `win-x64`, `linux-x64`, `linux-musl-x64`, `linux-arm64`, `osx-arm64` |
| `OtioSharp.Adapters.Cmx3600` | CMX 3600 EDL adapter |
| `OtioSharp.Adapters.Fcpx` | FCPXML adapter |
| `OtioSharp.Bundles` | `.otioz` and `.otiod` bundles |

## Example usage

Install the package. It restores the native library for your platform.

```bash
dotnet add package OtioSharp --prerelease
```

The snippets below assume `using OtioSharp;`. They are built and run as tests from
`samples/Examples`, and a test fails when this file drifts from that source.

### Read a file

```csharp readme:read-file
using var timeline = (Timeline)OtioObject.ReadFile("simple_cut.otio");
Console.WriteLine($"{timeline.Name}: {timeline.Duration.ToSeconds()} s");
```

### Walk the timeline

A timeline holds a `Stack` of tracks; each track holds clips, gaps and transitions. `RangeOfChildAtIndex`
gives the range a child covers inside its track.

```csharp readme:walk-timeline
using var timeline = (Timeline)OtioObject.ReadFile("simple_cut.otio");
foreach (var child in timeline.Tracks.Children)
{
    if (child is not Track track)
    {
        continue;
    }

    Console.WriteLine($"{track.Name} ({track.Kind})");
    for (var i = 0; i < track.Children.Count; i++)
    {
        if (track.Children[i] is Clip clip)
        {
            var range = track.RangeOfChildAtIndex(i);
            Console.WriteLine($"  {clip.Name} starts at {range.StartTime.ToTimecode(24)} for {range.Duration.Value} frames");
        }
    }
}
```

### Build a timeline and write it

```csharp readme:build-and-write
using var timeline = new Timeline { Name = "my cut" };
var track = new Track { Name = "V1", Kind = "Video" };
timeline.Tracks.Children.Add(track);

var clip = new Clip
{
    Name = "shot 1",
    SourceRange = new TimeRange(new RationalTime(10, 24), new RationalTime(48, 24)),
    MediaReference = new ExternalReference
    {
        TargetUrl = "file:///media/shot1.mov",
        AvailableRange = new TimeRange(new RationalTime(0, 24), new RationalTime(240, 24)),
    },
};
track.Children.Add(clip);

timeline.WriteFile("my_cut.otio");
Console.WriteLine($"duration: {timeline.Duration.ToSeconds()} s");
```

### Read and write an EDL

The CMX 3600 adapter ships as a separate package, `OtioSharp.Adapters.Cmx3600`, and needs
`using OtioSharp.Adapters.Cmx3600;`.

```csharp readme:edl
using var timeline = new Timeline { Name = "my cut" };
var track = new Track { Name = "V1", Kind = "Video" };
timeline.Tracks.Children.Add(track);
track.Children.Add(new Clip
{
    Name = "shot 1",
    SourceRange = new TimeRange(new RationalTime(86400, 24), new RationalTime(48, 24)),
    MediaReference = new ExternalReference { TargetUrl = "file:///media/shot1.mov" },
});

File.WriteAllText("cut.edl", Cmx3600.Write(timeline, new Cmx3600WriteOptions { Style = Cmx3600Style.Avid }));

using var fromEdl = Cmx3600.ReadFile("cut.edl", new Cmx3600ReadOptions { Rate = 24 });
Console.WriteLine($"{fromEdl.FindClips().Count} clip, {fromEdl.Duration.ToSeconds()} s");
```

More guides are on the [wiki](https://github.com/vecchiotom/otiosharp/wiki); the sources are in [`docs/wiki`](https://github.com/vecchiotom/otiosharp/blob/main/docs/wiki).

## EDL adapter

`OtioSharp.Adapters.Cmx3600` is a C# port of the OpenTimelineIO `cmx_3600` adapter: it reads and
writes CMX 3600 EDL text as OtioSharp timelines, with no Python.

    dotnet add package OtioSharp.Adapters.Cmx3600 --prerelease

```csharp
using OtioSharp.Adapters.Cmx3600;

var timeline = Cmx3600.ReadFile("cut.edl", new Cmx3600ReadOptions { Rate = 25 });
string edl = Cmx3600.Write(timeline, new Cmx3600WriteOptions { Style = Cmx3600Style.Nucoda });
```

Its behavior is checked against the Python adapter as a test oracle, see [`tests/Parity/README.md`](https://github.com/vecchiotom/otiosharp/blob/main/tests/Parity/README.md).

## File bundles

`OtioSharp.Bundles` is a C# port of the OpenTimelineIO `otioz` and `otiod` adapters. It packs a timeline
and the local media it references into a zip archive (`.otioz`) or a directory (`.otiod`) and reads it
back, with no Python. The archive reader treats every file as hostile: it refuses path traversal,
links, zip bombs and oversized entries, and it never fetches a URL.

    dotnet add package OtioSharp.Bundles --prerelease

```csharp readme:bundles
var work = Directory.CreateTempSubdirectory("otio-bundle-");
File.WriteAllBytes(Path.Combine(work.FullName, "shot1.mov"), [0, 1, 2, 3]);

using var timeline = new Timeline { Name = "hand-off" };
var track = new Track { Name = "V1", Kind = "Video" };
timeline.Tracks.Children.Add(track);
track.Children.Add(new Clip { Name = "shot 1", MediaReference = new ExternalReference { TargetUrl = "shot1.mov" } });

var bundle = Path.Combine(work.FullName, "hand-off.otioz");
OtioBundle.WriteOtioz(timeline, bundle, new BundleWriteOptions { MediaBaseDirectory = work.FullName, MediaRoots = [work.FullName] });

using var packed = (Timeline)OtioBundle.ReadOtioz(bundle);
var reference = (ExternalReference)packed.FindClips()[0].MediaReference!;
Console.WriteLine(reference.TargetUrl);
work.Delete(true);
```

See [`src/OtioSharp.Bundles/README.md`](https://github.com/vecchiotom/otiosharp/blob/main/src/OtioSharp.Bundles/README.md) for the options, the limits and the differences from upstream, and
[`tests/ParityBundles/README.md`](https://github.com/vecchiotom/otiosharp/blob/main/tests/ParityBundles/README.md) for how the behavior is checked against the Python adapters.

## Platforms

| RID | Built on | Minimum OS |
| --- | --- | --- |
| `win-x64` | Windows Server 2022, MSVC (static CRT) | Windows 10 or newer |
| `linux-x64` | AlmaLinux 8 (manylinux_2_28), glibc 2.28 | glibc 2.28 or newer (Debian 10+, Ubuntu 20.04+, RHEL 8+) |
| `linux-arm64` | AlmaLinux 8 (manylinux_2_28), glibc 2.28 | glibc 2.28 or newer |
| `linux-musl-x64` | Alpine 3.20 | Alpine 3.20 (musl) |
| `osx-arm64` | macOS 15, deployment target 13.0 | macOS 13 (Apple silicon) |

Managed targets: `net8.0` and `net10.0`. The C++ runtime is linked statically on Linux, so no
`libstdc++` is needed on the host.

## Security notes

- Parsing untrusted `.otio` input: `OtioObject.ReadFile`, `ReadString` and `ReadStream` read the
  content once, bounded by `OtioReadOptions` (default 256 nesting levels, 64 MiB, 200,000 OTIO objects, 3,000,000 values, 33,554,432 units of parse work and 64 levels of object nesting; change it per
  call by passing your own `OtioReadOptions`; `OtioReadOptions.Default` is an immutable shared instance
  and there is no process-wide setting), check size and depth, and parse that same content.
  The native parser applies the same checks to every text it parses and refuses text nested deeper
  than 1024 levels. Writing or cloning an object tree nested deeper than 64 levels is refused
  instead of overflowing the stack; objects nested inside metadata sit outside that cap and are bounded by the read limits. See the wiki page "Security notes and limits" for what each limit bounds.
- `OTIOSHARP_NATIVE_DIR` makes OtioSharp load the native library from the directory it names. Treat
  it like any other library search path and do not let untrusted users set it.
- Native binaries are built with stack protector, `_FORTIFY_SOURCE`, full RELRO and non-executable
  stack on Linux, and with control-flow guard, CET compatibility and ASLR on Windows.

## Performance

Method: the same operations (read and write `.otio`, walk all clips, read and write CMX 3600 EDL) run on the same generated timelines of 10, 1,000 and 50,000 clips with OtioSharp (BenchmarkDotNet) and with the Python `opentimelineio` package (pyperf), on the same GitHub Actions runner; times are medians and memory is the peak resident-memory growth of a fresh process.

Run of 2026-12-08 on commit `7e1fb96` ([workflow run](https://github.com/vecchiotom/otiosharp/actions/runs/48097761288)). Numbers vary by runner.

**ubuntu-24.04 (linux-x64)** (Ubuntu 24.04.5 LTS, kernel 7.0.0-1018-aws, Intel(R) Xeon(R) 6975P-C, 4 cores, 15.3 GiB RAM, .NET SDK 10.0.404, Python 3.12.16, opentimelineio 0.18.1, otio-cmx3600-adapter 1.0.0, BenchmarkDotNet 0.15.8)

| Operation (50,000 clips) | OtioSharp median | Python median | Faster | Peak RSS growth, OtioSharp / Python |
|---|---:|---:|---|---:|
| Read .otio | 1.241 s | 911.313 ms | Python faster, 1.36x | 385.3 MiB / 222.6 MiB |
| Write .otio | 556.476 ms | 826.195 ms | OtioSharp faster, 1.48x | 660.0 KiB / 396.0 KiB |
| Walk all clips | 58.624 ms | 76.359 ms | OtioSharp faster, 1.30x | 5.4 MiB / 5.9 MiB |
| Read EDL | 511.254 ms | 13.365 s | OtioSharp faster, 26.14x | 171.4 MiB / 87.1 MiB |
| Write EDL | 1.368 s | 4.807 s | OtioSharp faster, 3.51x | 197.5 MiB / 34.6 MiB |

**ubuntu-24.04-arm (linux-arm64)** (Ubuntu 24.04.5 LTS, kernel 7.0.0-1020-azure, Neoverse-N2, 4 cores, 15.6 GiB RAM, .NET SDK 10.0.404, Python 3.12.16, opentimelineio 0.18.1, otio-cmx3600-adapter 1.0.0, BenchmarkDotNet 0.15.8)

| Operation (50,000 clips) | OtioSharp median | Python median | Faster | Peak RSS growth, OtioSharp / Python |
|---|---:|---:|---|---:|
| Read .otio | 1.399 s | 995.189 ms | Python faster, 1.41x | 385.5 MiB / 221.1 MiB |
| Write .otio | 745.788 ms | 1.326 s | OtioSharp faster, 1.78x | 740.0 KiB / 396.0 KiB |
| Walk all clips | 74.203 ms | 110.758 ms | OtioSharp faster, 1.49x | 5.9 MiB / 6.0 MiB |
| Read EDL | 658.467 ms | 5.058 s | OtioSharp faster, 7.68x | 157.4 MiB / 88.9 MiB |
| Write EDL | 1.272 s | 7.867 s | OtioSharp faster, 6.18x | 197.9 MiB / 34.7 MiB |

The numbers were measured on main at `7e1fb96`, which includes everything merged to main up to that commit: the 0.1.0-preview.3 read limits, the single-buffer read path, the FCPXML writer budgets and the native streaming `.otio` writer. The Write EDL rows come from a run before #32. EDL write memory dropped to about 18 MiB at 50,000 clips after #32 (measured locally; the CI benchmark will be refreshed). That figure holds on the direct path, which is every write except the Premiere style or a first track with transitions. OtioSharp's read includes the read-limit guard, which Python's does not.

In this run, on x64, Python is faster for write .otio at 10 clips; read .otio at 1,000 clips; read .otio at 50,000 clips; the timings are equal for walk all clips at 1,000 clips, and OtioSharp has lower peak memory in 3 of 15 rows. In this run, on arm64, Python is faster for read .otio at 1,000 clips; read .otio at 50,000 clips; the timings are equal for walk all clips at 10 clips, and OtioSharp has lower peak memory in 3 of 15 rows.

Peak memory is still higher in OtioSharp for some 50,000-clip rows (reads, and EDL writes before #32); reducing it is tracked for 0.2. Details, all sizes, input sizes, and the earlier runs are on the wiki Performance page; reproduce with `bench/README.md`.

## API documentation

The API reference is generated with docfx (`docs/index.md`, `docfx.json`). Build it locally with:

    dotnet tool restore
    dotnet docfx metadata docfx.json
    dotnet docfx build docfx.json --warningsAsErrors

The wiki pages live in `docs/wiki` and are published to the repository wiki by the `wiki`
workflow on each release tag. Regenerate the API reference pages locally with
`tools/generate-wiki.sh`.

## Build from source

    git clone --recurse-submodules https://github.com/vecchiotom/otiosharp
    cmake -S native/otio_c -B build/native
    cmake --build build/native -j
    mkdir -p runtimes/linux-x64/native && cp build/native/libotiosharp_native.so runtimes/linux-x64/native/
    dotnet test

The managed library looks for the native library only in the directory named by `OTIOSHARP_NATIVE_DIR`,
then `runtimes/<rid>/native` next to the application, then the application directory. If none holds it,
loading fails with a `DllNotFoundException` that lists those paths; the operating system search path is
never used. `win-arm64`, `win-x86` and `osx-x64` have no native package: build `native/otio_c` and set
`OTIOSHARP_NATIVE_DIR`.

Packing needs the native library for every RID under `runtimes/<rid>/native` (CI builds them). See
[`docs/RELEASING.md`](https://github.com/vecchiotom/otiosharp/blob/main/docs/RELEASING.md).

## Behavior notes

- Threading: the OpenTimelineIO object graph is not thread-safe. The native shim serializes every entry point (including release on the finalizer thread) with one process-wide lock, which makes concurrent use of independent objects safe, but a graph shared between threads still needs the caller's own synchronization.
- Untrusted input: `OtioObject.ReadFile` and `ReadString` check size and nesting depth before parsing (`OtioReadOptions`, default 256 levels, 64 MiB, 200,000 OTIO objects, 3,000,000 values, 33,554,432 units of parse work and 64 levels of object nesting; change per call by passing your own `OtioReadOptions`; there is no process-wide setting). The native parser also refuses text nested deeper than 1024 levels. Objects built through the API are checked for cycles on insert, and writing or cloning a tree nested deeper than 64 object levels is refused.
- Equality: `RationalTime` and `TimeRange` compare like opentime (values rescaled across rates, ranges within 1/384000 s). `GetHashCode` for `RationalTime` rounds to microseconds, and for `TimeRange` it is constant.
- Metadata: dictionaries are read and written whole as JSON on each access, so each write is a read-modify-write, and every `Count`, indexer or `TryGetValue` call re-reads the whole dictionary. Values that are OpenTimelineIO objects cannot be stored. NaN and infinities round trip. The strings `@@otio-nan`, `@@otio-inf` and `@@otio-ninf` are reserved.
- Native library mismatch: the ABI version is checked when the native library first loads. A mismatch surfaces as a `TypeInitializationException` wrapping an `OtioException`, for the rest of the process.

## FCPXML adapter

`OtioSharp.Adapters.Fcpx` is a C# port of the OpenTimelineIO `fcpx_xml` adapter: it reads and writes
Final Cut Pro X FCPXML (resources, spine, gaps, compound clips, connected clips as stacked tracks, markers)
as OtioSharp objects, with no Python.

    dotnet add package OtioSharp.Adapters.Fcpx --prerelease

```csharp readme:fcpx
using var timeline = new Timeline { Name = "my cut" };
var track = new Track { Name = "V1", Kind = "Video" };
timeline.Tracks.Children.Add(track);
track.Children.Add(new Clip
{
    Name = "shot 1",
    SourceRange = new TimeRange(new RationalTime(0, 24), new RationalTime(48, 24)),
    MediaReference = new ExternalReference
    {
        TargetUrl = "file:///media/shot1.mov",
        AvailableRange = new TimeRange(new RationalTime(0, 24), new RationalTime(240, 24)),
    },
});

string xml = Fcpx.Write(timeline);
using var fromXml = Fcpx.AsTimeline(Fcpx.ReadString(xml));
Console.WriteLine($"{fromXml.FindClips().Count} clip, {fromXml.Duration.ToSeconds()} s");
```

Exact NTSC rates (29.97, 23.976, 59.94) are available with `ExactRates` on the read and write options;
by default they are read at integer rates, as upstream does.
Untrusted input is expected: DTDs and entities are refused, and sizes, depth and counts are bounded. Its
behavior is checked against the Python adapter as a test oracle, see
[`tests/OtioSharp.Adapters.Fcpx.Tests/Parity/README.md`](https://github.com/vecchiotom/otiosharp/blob/main/tests/OtioSharp.Adapters.Fcpx.Tests/Parity/README.md).

## License

Apache-2.0. See [`LICENSE`](https://github.com/vecchiotom/otiosharp/blob/main/LICENSE) and [`NOTICE`](https://github.com/vecchiotom/otiosharp/blob/main/NOTICE). Licence texts of the bundled native components (OpenTimelineIO, Imath, RapidJSON) are in [`THIRD-PARTY-NOTICES.txt`](https://github.com/vecchiotom/otiosharp/blob/main/THIRD-PARTY-NOTICES.txt), which ships in every package.
