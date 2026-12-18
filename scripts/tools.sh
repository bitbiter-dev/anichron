#!/usr/bin/env bash
# Usage: scripts/tools.sh --build
#        scripts/tools.sh <tool> [<argument>...]
#
# Builds src/Anichron.Tools whole into a new temporary directory outside the
# checkout, obj/ included, so a tool may remove the worktree it runs from
# (land) and the build shares nothing with a concurrent one (a Stryker run). --build prints the built
# Anichron.Tools.dll's path; otherwise <tool> runs from it, in the caller's
# directory, with its exit code. The directory is left for the OS to reclaim.
#
# Exit 1: the build failed, its output on stderr.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
out=$(mktemp -d "${TMPDIR:-/tmp}/anichron-tools.XXXXXXXX")
build=$(dotnet build "$here/../src/Anichron.Tools" --artifacts-path "$out" -v quiet -nologo 2>&1) || { printf '%s\n' "$build" >&2; exit 1; }
dll="$out/bin/Anichron.Tools/debug/Anichron.Tools.dll"
if [ "${1-}" = --build ]; then
  echo "$dll"
  exit 0
fi
exec dotnet "$dll" "$@"
