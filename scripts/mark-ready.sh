#!/usr/bin/env bash
# Usage: scripts/mark-ready.sh <issue> [--release <label>]
#
# Moves an issue to ready-for-agent and waits for the Issue readiness bot
# (.github/workflows/issue-readiness.yml) to keep it there; --release adds a
# release label in the same edit. What it checks, edits and waits for is
# Anichron.Tools.MarkReady.ReadyMarker (src/Anichron.Tools), run by
# scripts/tools.sh.
#
# Exit 0: the issue kept ready-for-agent. Exit 1: a part is missing or the
# repository has no such release label (no label changed), the bot moved the
# issue back (its comment is printed), a wait timed out, or gh, a script, or
# the tool's build failed. Exit 2: usage. A signal's code: scripts/tools.sh.
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
exec "$here/tools.sh" mark-ready "$@"
