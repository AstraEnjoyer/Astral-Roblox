#!/usr/bin/env bash
# Run from a checkout on Linux with the .NET 10 SDK, zip and unzip.
set -euo pipefail
cd "$(dirname "$0")/.."
project=src/Astral.Desktop
version=$(dotnet msbuild "$project" -getProperty:Version)
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "Expected a milestone version." >&2; exit 1; }
if [[ -n "${1:-}" && "$1" != "v$version" ]]; then
    echo "The tag $1 does not match Astral v$version." >&2
    exit 1
fi

name="Astral-$version-win-x64"
mkdir -p artifacts
stage=$(mktemp -d "$PWD/artifacts/staging.XXXXXXXX")
trap 'rm -rf -- "$stage"' EXIT
dotnet publish "$project" -c Release -r win-x64 --self-contained true \
    -p:DebugType=None -p:DebugSymbols=false -o "$stage/$name"
cp -r LICENSE README.md docs "$stage/$name/"
(
    cd "$stage"
    test -s "$name/Astral.exe"
    test -s "$name/coreclr.dll"
    zip -q -r "$name.zip" "$name" -x '*.pdb'
    unzip -tq "$name.zip"
    sha256sum "$name.zip" > "$name.zip.sha256"
)
mv "$stage/$name.zip" "$stage/$name.zip.sha256" artifacts/
cat "artifacts/$name.zip.sha256"
