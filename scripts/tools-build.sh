#!/usr/bin/env bash
# Usage: scripts/tools-build.sh
#
# Builds src/Anichron.Tools into a new temporary directory outside the
# worktree, and prints the path of its Anichron.Tools.dll. The build stays
# incremental against the worktree's obj/, and the tool runs on while the
# worktree's own build output changes or goes. The OS reclaims the directory.
#
# Exit 0: built. Exit 1: it did not build; the build's output on stderr.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
out=$(mktemp -d "${TMPDIR:-/tmp}/anichron-tools.XXXXXXXX")
build=$(dotnet build src/Anichron.Tools -o "$out" -v quiet -nologo 2>&1) || { printf '%s\n' "$build" >&2; exit 1; }
echo "$out/Anichron.Tools.dll"
