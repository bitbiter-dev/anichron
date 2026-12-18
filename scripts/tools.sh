#!/usr/bin/env bash
# Usage: scripts/tools.sh --build
#        scripts/tools.sh <tool> [<argument>...]
#
# Builds src/Anichron.Tools into a new temporary directory outside the
# checkout, incrementally against the checkout's own obj/, so a tool may
# remove the worktree it runs from (land). --build prints the built
# Anichron.Tools.dll's path; otherwise <tool> runs from it, in the caller's
# directory, with its exit code. The directory is left for the OS to reclaim.
#
# Exit 1: the build failed, its output on stderr.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
out=$(mktemp -d "${TMPDIR:-/tmp}/anichron-tools.XXXXXXXX")
build=$(dotnet build "$here/../src/Anichron.Tools" -o "$out" -v quiet -nologo 2>&1) || { printf '%s\n' "$build" >&2; exit 1; }
if [ "${1-}" = --build ]; then
  echo "$out/Anichron.Tools.dll"
  exit 0
fi
exec dotnet "$out/Anichron.Tools.dll" "$@"
