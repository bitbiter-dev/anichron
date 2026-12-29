#!/usr/bin/env bash
# Usage: scripts/slots.sh [--watch]
#
# Shows the machine's `heavy`, `light` and `land` locks: how many slots each
# has, which runs hold them (●), and which wait (○), in the order they are
# served, with each run's worktree and how long it has held or waited. A
# landing says its PR and step. A run from an older worktree says less.
# --watch shows it again every few seconds, until Ctrl-C. It takes no slot and
# asks GitHub nothing: Anichron.Tools.Slots (src/Anichron.Tools), run by
# scripts/tools.sh.
#
# Exit 0: shown. Exit 1: git or the tool's build failed. Exit 2: usage.
# A signal's code: scripts/tools.sh.
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
exec "$here/tools.sh" slots "$@"
