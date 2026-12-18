#!/bin/sh
set -eu
cd "$(git rev-parse --show-toplevel)"
if git config --get core.hooksPath >/dev/null; then
    echo 'A custom hooks directory is configured. Existing hooks left unchanged.' >&2
    exit 1
fi
source_hook=scripts/hooks/commit-msg
target=$(git rev-parse --git-path hooks/commit-msg)
mkdir -p "$(dirname "$target")"
if [ -L "$target" ] || { [ -e "$target" ] && ! cmp -s "$source_hook" "$target"; }; then
    echo 'Existing commit-msg hook left unchanged.' >&2
    exit 1
fi
cp "$source_hook" "$target"
chmod +x "$target"
echo 'Codex co-author attribution enabled for this clone.'
