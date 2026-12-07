# OtioSharp

Unofficial .NET bindings for [OpenTimelineIO](https://github.com/AcademySoftwareFoundation/OpenTimelineIO).

Status: early work in progress. Currently a native C shim over the OpenTimelineIO C++ core
(`native/otio_c`) plus a minimal managed wrapper that reads and writes `.otio` files.

## Layout

- `native/OpenTimelineIO`: upstream submodule pinned to v0.18.1
- `native/otio_c`: C ABI shim, CMake target `otiosharp_native`
- `src/OtioSharp`: managed library (P/Invoke)
- `tests/OtioSharp.Tests`: xunit tests

## Build

    git clone --recurse-submodules https://github.com/vecchiotom/otiosharp
    cmake -S native/otio_c -B build/native
    cmake --build build/native -j
    mkdir -p runtimes/linux-x64/native && cp build/native/libotiosharp_native.so runtimes/linux-x64/native/
    dotnet test

The managed library looks for the native library in `runtimes/<rid>/native` next to the
application, or in the directory named by `OTIOSHARP_NATIVE_DIR`.

## License

Apache-2.0. See `LICENSE` and `NOTICE`.
