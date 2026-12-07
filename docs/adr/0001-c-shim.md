# ADR 0001: Own the C shim instead of using OpenTimelineIO-C-Bindings

Status: accepted

## Context

OpenTimelineIO is a C++ library. .NET can only call it through a C ABI. A community
repository, OpenTimelineIO-C-Bindings, offers a C wrapper, but its maintenance is uncertain and
it tracks the C++ core on its own schedule.

## Decision

OtioSharp owns a small C shim in `native/otio_c`, built by CMake as `otiosharp_native` against the
pinned OpenTimelineIO submodule.

- Opaque handles with explicit `otio_retain` / `otio_release`.
- UTF-8 strings; returned strings are malloc'd and freed with `otio_string_free`.
- Every function takes an `otio_error` out-parameter (code and message); no C++ exception crosses the ABI.
- Only `otio_*` symbols are exported; the C++ runtime is linked statically where the platform allows it.
- `otio_abi_version` lets the managed side check compatibility.

Ideas from OpenTimelineIO-C-Bindings may be reused. Its code is not copied unless its licence and
activity are verified first.

## Consequences

- We control the ABI and can test it directly from C and from .NET.
- We carry the cost of extending the shim whenever the managed object model needs more of the core.
- Upgrading OpenTimelineIO means bumping the submodule and rebuilding; the ABI stays stable.
