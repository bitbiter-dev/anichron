#!/usr/bin/env bash
# Usage: scripts/tools-build.sh
#
# Builds src/Anichron.Tools into a new temporary directory outside the
# worktree, and prints the path of its Anichron.Tools.dll. The build stays
# incremental against the worktree's obj/, and the tool runs on while the
# worktree's own build output changes or goes. The OS reclaims the directory.
# Builds take turns under the `tools-build` lock (scripts/with-lock.sh), looking
# every second, since a build takes a few.
#
# Exit 0: built. Exit 1: it did not build; the build's output on stderr.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
out=$(mktemp -d "${TMPDIR:-/tmp}/anichron-tools.XXXXXXXX")
log=$(mktemp "${TMPDIR:-/tmp}/anichron-tools-build.XXXXXXXX")
trap 'rm -f "$log"' EXIT
WITH_LOCK_POLL_SECONDS=1 scripts/with-lock.sh tools-build bash -c 'exec dotnet build src/Anichron.Tools -o "$1" -v quiet -nologo >"$2" 2>&1' bash "$out" "$log" \
  || { cat "$log" >&2; exit 1; }
echo "$out/Anichron.Tools.dll"
