# Native packages and platforms

`OtioSharp` wraps the OpenTimelineIO C++ core through a small C ABI. The native library ships in one package per runtime identifier (RID), and `OtioSharp` depends on all five, so NuGet restores the one that matches your platform.

| RID | Package | Built on | Minimum OS |
| --- | --- | --- | --- |
| `win-x64` | `OtioSharp.Native.win-x64` | Windows Server 2022, MSVC (static CRT) | Windows 10 or newer |
| `linux-x64` | `OtioSharp.Native.linux-x64` | AlmaLinux 8 (manylinux_2_28), glibc 2.28 | glibc 2.28 or newer (Debian 10+, Ubuntu 20.04+, RHEL 8+) |
| `linux-arm64` | `OtioSharp.Native.linux-arm64` | AlmaLinux 8 (manylinux_2_28), glibc 2.28 | glibc 2.28 or newer |
| `linux-musl-x64` | `OtioSharp.Native.linux-musl-x64` | Alpine 3.20 | Alpine 3.20 (musl) |
| `osx-arm64` | `OtioSharp.Native.osx-arm64` | macOS 15, deployment target 13.0 | macOS 13 (Apple silicon) |

The C++ runtime is linked statically on Linux, so no `libstdc++` is needed on the host.

## Where the library is loaded from

The managed library looks in exactly this order: the directory named by the `OTIOSHARP_NATIVE_DIR` environment variable (when set; a relative path is resolved against the current directory once, to a full path), `runtimes/<rid>/native` under the application directory, then the application directory itself. These are the only locations. If none of them holds a loadable library, loading fails with a `DllNotFoundException` whose message lists every path that was tried; the operating system default search (the current directory, `PATH`, the system folders) is never used, so a library planted there is never picked up.

Platforms without a native package are unsupported: `win-arm64`, `win-x86` and `osx-x64` (Intel Macs, including Apple silicon under Rosetta). On them the same `DllNotFoundException` says so. To run there, build `native/otio_c` from source (see below) and set `OTIOSHARP_NATIVE_DIR` to the folder that holds the library.

## Version mismatch

The native ABI version is checked when the library first loads. A mismatch surfaces as a `TypeInitializationException` wrapping an `OtioException`, for the rest of the process. Keep `OtioSharp` and its native packages on the same version.

## Build from source

```bash
git clone --recurse-submodules https://github.com/vecchiotom/otiosharp
cmake -S native/otio_c -B build/native
cmake --build build/native -j
mkdir -p runtimes/linux-x64/native && cp build/native/libotiosharp_native.so runtimes/linux-x64/native/
dotnet test
```
