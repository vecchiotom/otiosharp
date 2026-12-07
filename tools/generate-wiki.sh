#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"

dotnet build src/OtioSharp/OtioSharp.csproj --configuration Release --framework net10.0 -p:MinVerSkip=true
assemblies=(src/OtioSharp/bin/Release/net10.0/OtioSharp.dll)

adapter=src/OtioSharp.Adapters.Cmx3600/OtioSharp.Adapters.Cmx3600.csproj
if [ -f "$adapter" ]; then
  dotnet build "$adapter" --configuration Release --framework net10.0 -p:MinVerSkip=true
  assemblies+=(src/OtioSharp.Adapters.Cmx3600/bin/Release/net10.0/OtioSharp.Adapters.Cmx3600.dll)
fi

bundles=src/OtioSharp.Bundles/OtioSharp.Bundles.csproj
if [ -f "$bundles" ]; then
  dotnet build "$bundles" --configuration Release --framework net10.0 -p:MinVerSkip=true
  assemblies+=(src/OtioSharp.Bundles/bin/Release/net10.0/OtioSharp.Bundles.dll)
fi

fcpx=src/OtioSharp.Adapters.Fcpx/OtioSharp.Adapters.Fcpx.csproj
if [ -f "$fcpx" ]; then
  dotnet build "$fcpx" --configuration Release --framework net10.0 -p:MinVerSkip=true
  assemblies+=(src/OtioSharp.Adapters.Fcpx/bin/Release/net10.0/OtioSharp.Adapters.Fcpx.dll)
fi

rm -f docs/wiki/API-*.md
dotnet run --project tools/WikiGen --configuration Release -- --out docs/wiki "${assemblies[@]}"
