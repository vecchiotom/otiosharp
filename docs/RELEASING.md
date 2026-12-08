# Releasing

Versions come from git tags through MinVer (`v` prefix). A commit without a tag builds as
`0.1.0-preview.0.<height>`; a tag `v0.1.0-preview.1` produces `0.1.0-preview.1`.

## Packages

- `OtioSharp.Native.win-x64`, `.linux-x64`, `.linux-musl-x64`, `.linux-arm64`, `.osx-arm64`: each
  carries `runtimes/<rid>/native/`.
- `OtioSharp`: the managed library (`net8.0`, `net10.0`) depending on all five native packages,
  with a `.snupkg` symbol package and SourceLink.
- `OtioSharp.Adapters.Cmx3600`: the CMX 3600 EDL adapter (`net8.0`, `net10.0`) depending on
  `OtioSharp`, versioned from the same tag, with a `.snupkg` symbol package and SourceLink.
- `OtioSharp.Bundles`: the OTIOZ and OTIOD bundle adapters (`net8.0`, `net10.0`) depending on
  `OtioSharp`, versioned from the same tag, with a `.snupkg` symbol package and SourceLink.
- `OtioSharp.Adapters.Fcpx`: the FCPXML adapter (`net8.0`, `net10.0`), packed and versioned the same way.

## Release notes

Release notes live in `CHANGELOG.md`. Before tagging, move the entries for the release under a
`## [<version>]` heading and add the compare link at the bottom. Copy that section into the GitHub
release description by hand; the release workflow does not create a GitHub release.

## Cutting a preview

1. Make sure the default branch is green, and date the CHANGELOG heading of the release
   (`## [<version>] - <date>`) and point the `[Unreleased]` link at `<tag>...HEAD`. Merge that change
   to `main` before tagging.
2. Create a signed, annotated tag on the commit to release and verify it:

       git tag -s v0.1.0-preview.1 -m "0.1.0-preview.1"
       git tag -v v0.1.0-preview.1

3. Confirm the tagged commit is on `main` before pushing the tag:

       git fetch origin main
       git merge-base --is-ancestor v0.1.0-preview.1^{commit} origin/main && echo "on main"

   Push the tag only when this prints `on main`:

       git push origin v0.1.0-preview.1

4. The `release` workflow builds every RID, packs and runs the consumer smoke test on every RID. It
   pushes to nuget.org only when the repository variable `NUGET_USER` is set; otherwise it skips
   the push with a notice. Tags are the only thing that triggers it. Never retag: a published version
   is immutable, so cut the next `-preview.N` instead.

## Guards

- Publishing uses nuget.org trusted publishing; no long-lived API key is stored. The `publish` job
  runs in the GitHub environment `nuget` with `id-token: write` (only that job), exchanges the
  workflow's OIDC token for a short-lived key through `NuGet/login`, and pushes with it.
- The push runs only when the repository variable `NUGET_USER` is set; when it is empty the job
  prints a notice and skips the push, after the packages were built and uploaded.
- Tags containing `-preview` are accepted. A stable tag (`v0.1.0`) is refused until the repository
  variable `ALLOW_STABLE_RELEASE` is set to `true`. Any other prerelease suffix is refused.

## Trusted publishing setup

On nuget.org, add a trusted publishing policy for the package owner with these values:

| Field | Value |
|---|---|
| Repository owner | `vecchiotom` |
| Repository | `otiosharp` |
| Workflow file | `release.yml` |
| Environment | `nuget` |

Then create the GitHub environment `nuget` and set the repository variable `NUGET_USER` to the
nuget.org account name that owns the policy.

## Local pack

Place the native libraries under `runtimes/<rid>/native/`, then:

    for rid in win-x64 linux-x64 linux-musl-x64 linux-arm64 osx-arm64; do
      dotnet pack "packaging/native/$rid/OtioSharp.Native.$rid.csproj" -c Release
    done
    dotnet pack src/OtioSharp/OtioSharp.csproj -c Release
    dotnet pack src/OtioSharp.Adapters.Cmx3600/OtioSharp.Adapters.Cmx3600.csproj -c Release
    dotnet pack src/OtioSharp.Bundles/OtioSharp.Bundles.csproj -c Release
    dotnet pack src/OtioSharp.Adapters.Fcpx/OtioSharp.Adapters.Fcpx.csproj -c Release
    dotnet build smoke/Consumer -p:OtioSharpVersion=<version>

Packages land in `artifacts/packages`.

## Wiki

The `wiki` workflow runs on every `v*` tag and on manual dispatch from `main`. It regenerates
`docs/wiki` with `tools/generate-wiki.sh` and pushes the pages to the repository wiki. When the
wiki repository does not exist yet it prints a notice and skips the push.
