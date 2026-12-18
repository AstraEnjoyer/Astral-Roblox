#!/usr/bin/env bash
# Publish the verified package for an existing milestone tag on GitHub.
set -euo pipefail
cd "$(dirname "$0")/.."
tag=${1:?Supply a version tag such as v0.7.0}
[[ "$tag" =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ ]] || exit 1
version=${tag#v}
name="Astral-$version-win-x64.zip"
notes="docs/releases/$tag.md"
test -s "$notes"
(cd artifacts && sha256sum --check "$name.sha256")

if ! gh release view "$tag" --json isDraft > /dev/null 2>&1; then
    gh release create "$tag" --verify-tag --draft --title "Astral $version" --notes-file "$notes"
fi
if [[ "$(gh release view "$tag" --json isDraft --jq .isDraft)" != true ]]; then
    echo "Refusing to replace a published milestone." >&2
    exit 1
fi
gh release upload "$tag" "artifacts/$name" "artifacts/$name.sha256" --clobber
gh release edit "$tag" --draft=false --latest --title "Astral $version" --notes-file "$notes"
