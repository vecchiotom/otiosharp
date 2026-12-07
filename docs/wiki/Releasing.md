# Releasing

Versions come from tags through MinVer (`v` prefix). A commit without a tag builds as `0.1.0-preview.0.<height>`; the tag `v0.1.0-preview.1` produces `0.1.0-preview.1`.

## Packages

- `OtioSharp.Native.win-x64`, `.linux-x64`, `.linux-musl-x64`, `.linux-arm64`, `.osx-arm64`: each carries `runtimes/<rid>/native/`.
- `OtioSharp`: the managed library (`net8.0`, `net10.0`) depending on all five native packages, with a `.snupkg` symbol package and SourceLink.
- `OtioSharp.Adapters.Cmx3600`: the CMX 3600 EDL adapter (`net8.0`, `net10.0`) depending on `OtioSharp`, versioned from the same tag, with a `.snupkg` symbol package and SourceLink.
- `OtioSharp.Adapters.Fcpx`: the FCPXML adapter (`net8.0`, `net10.0`), packed and versioned the same way.
- `OtioSharp.Bundles`: the OTIOZ and OTIOD bundle adapters (`net8.0`, `net10.0`) depending on `OtioSharp`, versioned from the same tag, with a `.snupkg` symbol package and SourceLink.

## Tags

- Preview tags (`vX.Y.Z-preview.N`) are accepted.
- A stable tag (`vX.Y.Z`) is refused until the repository variable `ALLOW_STABLE_RELEASE` is set to `true`.
- Any other tag shape is refused.
- Never retag. A published version is immutable, so cut the next `-preview.N` instead.

## What a tag triggers

The `release` workflow builds every RID, packs, and runs a consumer smoke test on every RID. It pushes to nuget.org through trusted publishing only when the repository variable `NUGET_USER` is set; otherwise it skips the push with a notice.

The `wiki` workflow also runs on a release tag. It regenerates `docs/wiki` and pushes it to the repository wiki. You can run it by hand from the Actions tab (`workflow_dispatch`).

The full procedure, including trusted publishing setup, is in [`docs/RELEASING.md`](https://github.com/vecchiotom/otiosharp/blob/main/docs/RELEASING.md).
