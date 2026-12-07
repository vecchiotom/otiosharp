#!/bin/sh
set -eu
INSTALLER_SHA256=082f7685e156738a1b2e2ed8381a621870d4ce8e8c59278034556f05c186eb2e
apt-get update -qq
apt-get install -y -qq --no-install-recommends curl ca-certificates libicu66 libssl1.1 zlib1g git >/dev/null
ldd --version | head -n 1
curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
echo "$INSTALLER_SHA256  /tmp/dotnet-install.sh" | sha256sum -c -
bash /tmp/dotnet-install.sh --version 8.0.428 --install-dir /opt/dotnet >/dev/null
export PATH=/opt/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
rm -f global.json
sed -i "s/net8.0;net10.0/net8.0/" src/OtioSharp/OtioSharp.csproj src/OtioSharp.Bundles/OtioSharp.Bundles.csproj tests/OtioSharp.Bundles.Tests/OtioSharp.Bundles.Tests.csproj
dotnet --version
dotnet test tests/OtioSharp.Bundles.Tests --configuration Release --framework net8.0 -p:MinVerSkip=true
