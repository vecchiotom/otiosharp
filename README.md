# OtioSharp

Unofficial .NET bindings for [OpenTimelineIO](https://github.com/AcademySoftwareFoundation/OpenTimelineIO) (OTIO).

OtioSharp wraps the official OpenTimelineIO C++ core through a small C ABI, so you can read, build
and write `.otio` timelines from C# with no Python at runtime and no extra native install.

OpenTimelineIO is a project of the Academy Software Foundation (ASWF) and is licensed under
Apache-2.0. OtioSharp is a community project and is not affiliated with or endorsed by ASWF or the
OpenTimelineIO project. See `NOTICE`.

## Install

    dotnet add package OtioSharp

`OtioSharp` depends on one native runtime package per platform (`OtioSharp.Native.<rid>`), so the
right library is restored automatically. Packages are currently published as `0.1.0-preview.N`;
pass `--prerelease` to `dotnet add package`.

## Quickstart

```csharp
using OtioSharp;

using var timeline = OtioObject.ReadFile("simple_cut.otio");
string json = timeline.ToJson();

using var copy = OtioObject.ReadString(json);
Console.WriteLine(OtioObject.NativeVersion);
```

## EDL adapter

`OtioSharp.Adapters.Cmx3600` is a C# port of the OpenTimelineIO `cmx_3600` adapter: it reads and
writes CMX 3600 EDL text as OtioSharp timelines, with no Python.

    dotnet add package OtioSharp.Adapters.Cmx3600

```csharp
using OtioSharp.Adapters.Cmx3600;

var timeline = Cmx3600.ReadFile("cut.edl", new Cmx3600ReadOptions { Rate = 25 });
string edl = Cmx3600.Write(timeline, new Cmx3600WriteOptions { Style = Cmx3600Style.Nucoda });
```

Its behavior is checked against the Python adapter as a test oracle, see `tests/Parity/README.md`.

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
  content once, bounded by `OtioReadOptions` (default 256 nesting levels and 64 MiB; change it per
  call by passing your own `OtioReadOptions`; `OtioReadOptions.Default` is an immutable shared instance
  and there is no process-wide setting), check size and depth, and parse that same content.
  The native parser has its own guard and refuses text nested deeper than 1024 levels. The
  remaining caveat is a very deep tree built in code, which can still exhaust the native stack
  when cloned or serialized. See "Behavior notes" above.
- `OTIOSHARP_NATIVE_DIR` makes OtioSharp load the native library from the directory it names. Treat
  it like any other library search path and do not let untrusted users set it.
- Native binaries are built with stack protector, `_FORTIFY_SOURCE`, full RELRO and non-executable
  stack on Linux, and with control-flow guard, CET compatibility and ASLR on Windows.

## API documentation

The API reference is generated with docfx (`docs/index.md`, `docfx.json`). Build it locally with:

    dotnet tool restore
    dotnet docfx metadata docfx.json
    dotnet docfx build docfx.json --warningsAsErrors

## Build from source

    git clone --recurse-submodules https://github.com/vecchiotom/otiosharp
    cmake -S native/otio_c -B build/native
    cmake --build build/native -j
    mkdir -p runtimes/linux-x64/native && cp build/native/libotiosharp_native.so runtimes/linux-x64/native/
    dotnet test

The managed library looks for the native library in `runtimes/<rid>/native` next to the
application, or in the directory named by `OTIOSHARP_NATIVE_DIR`.

Packing needs the native library for every RID under `runtimes/<rid>/native` (CI builds them). See
`docs/RELEASING.md`.

## Behavior notes

- Threading: the OpenTimelineIO object graph is not thread-safe. The native shim serializes every entry point (including release on the finalizer thread) with one process-wide lock, which makes concurrent use of independent objects safe, but a graph shared between threads still needs the caller's own synchronization.
- Untrusted input: `OtioObject.ReadFile` and `ReadString` check size and nesting depth before parsing (`OtioReadOptions`, default 256 levels and 64 MiB; change per call by passing your own `OtioReadOptions`; there is no process-wide setting). The native parser also refuses text nested deeper than 1024 levels. Objects built through the API are checked for cycles on insert, but very deep trees built in code can still exhaust the native stack when cloned or serialized.
- Equality: `RationalTime` and `TimeRange` compare like opentime (values rescaled across rates, ranges within 1/384000 s). `GetHashCode` for `RationalTime` rounds to microseconds, and for `TimeRange` it is constant.
- Metadata: dictionaries are read and written whole as JSON on each access, so each write is a read-modify-write. Values that are OpenTimelineIO objects cannot be stored. NaN and infinities round trip. The strings `@@otio-nan`, `@@otio-inf` and `@@otio-ninf` are reserved.
- Native library mismatch: the ABI version is checked when the native library first loads. A mismatch surfaces as a `TypeInitializationException` wrapping an `OtioException`, for the rest of the process.

## License

Apache-2.0. See `LICENSE` and `NOTICE`.
