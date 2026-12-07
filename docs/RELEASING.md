# Releasing

Versions come from git tags through MinVer (`v` prefix). A commit without a tag builds as
`0.1.0-preview.0.<height>`; a tag `v0.1.0-preview.1` produces `0.1.0-preview.1`.

## Packages

- `OtioSharp.Native.win-x64`, `.linux-x64`, `.linux-musl-x64`, `.linux-arm64`, `.osx-arm64`: each
  carries `runtimes/<rid>/native/`.
- `OtioSharp`: the managed library (`net8.0`, `net10.0`) depending on all five native packages,
  with a `.snupkg` symbol package and SourceLink.

## Cutting a preview

1. Make sure the default branch is green.
2. Create a signed, annotated tag on the commit to release and verify it:

       git tag -s v0.1.0-preview.1 -m "0.1.0-preview.1"
       git tag -v v0.1.0-preview.1
       git push origin v0.1.0-preview.1

3. The `release` workflow builds every RID, packs, runs the consumer smoke test on every RID and
   pushes to nuget.org. Tags are the only thing that triggers it. Never retag: a published version
   is immutable, so cut the next `-preview.N` instead.

## Guards

- The push step runs only when the repository secret `NUGET_API_KEY` exists; without it the
  workflow packs and uploads the packages and skips publishing.
- Tags containing `-preview` are accepted. A stable tag (`v0.1.0`) is refused until the repository
  variable `ALLOW_STABLE_RELEASE` is set to `true`. Any other prerelease suffix is refused.

## Local pack

Place the native libraries under `runtimes/<rid>/native/`, then:

    dotnet pack src/OtioSharp/OtioSharp.csproj -c Release
    dotnet build smoke/Consumer -p:OtioSharpVersion=<version>

Packages land in `artifacts/packages`.
