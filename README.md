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

- Parsing untrusted `.otio` input: OpenTimelineIO 0.18.1 parses JSON recursively and has no depth
  limit, so deeply nested input can overflow the native stack and terminate the process, which .NET
  cannot catch. Validate the size and nesting depth of untrusted input before calling `ReadString`
  or `ReadFile`, or parse it in an isolated worker process.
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

## License

Apache-2.0. See `LICENSE` and `NOTICE`.
