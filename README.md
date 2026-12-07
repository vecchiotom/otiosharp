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

## Behavior notes

- Threading: the OpenTimelineIO object graph is not thread-safe. The native shim serializes every entry point (including release on the finalizer thread) with one process-wide lock, which makes concurrent use of independent objects safe, but a graph shared between threads still needs the caller's own synchronization.
- Untrusted input: `OtioObject.ReadFile` and `ReadString` check size and nesting depth before parsing (`OtioReadOptions`, default 256 levels and 64 MiB; change per call or through `OtioReadOptions.Default`). The native parser also refuses text nested deeper than 1024 levels. Objects built through the API are checked for cycles on insert, but very deep trees built in code can still exhaust the native stack when cloned or serialized.
- Equality: `RationalTime` and `TimeRange` compare like opentime (values rescaled across rates, ranges within 1/384000 s). `GetHashCode` for `RationalTime` rounds to microseconds, and for `TimeRange` it is constant.
- Metadata: dictionaries are read and written whole as JSON on each access, so each write is a read-modify-write. Values that are OpenTimelineIO objects cannot be stored. NaN and infinities round trip. The strings `@@otio-nan`, `@@otio-inf` and `@@otio-ninf` are reserved.
- Native library mismatch: the ABI version is checked when the native library first loads. A mismatch surfaces as a `TypeInitializationException` wrapping an `OtioException`, for the rest of the process.

## License

Apache-2.0. See `LICENSE` and `NOTICE`.
