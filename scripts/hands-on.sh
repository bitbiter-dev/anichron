#!/usr/bin/env bash
# Usage: scripts/hands-on.sh [check | floor]
#
# The hands-on wizard: runs the hands-on checks of tools/hands-on/checks.json
# (tools/hands-on/README.md) on one device against the running testbed
# (scripts/testbed.sh) and writes their report. How a run goes:
# Anichron.Tools.HandsOn.Wizard (src/Anichron.Tools), run by scripts/tools.sh.
#
# `check` validates the checks file. `floor` prints, as JSON, what the finished
# reports of the ios-floor-simulator say of each commit they were answered on:
# its blocking checks with an issue, and those with no answer (Floor, beside the
# wizard). The release wizard reads it.
#
# Its HANDS_ON_* settings and their defaults are HandsOnTool's.
#
# Exit: 0 done or stopped; 1 an invalid checks file, a failed step or reset,
# or the tool did not build; 2 usage; a signal's code (scripts/tools.sh).
set -euo pipefail

case "${1:-}" in
  -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
esac

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
exec "$here/tools.sh" hands-on "$@"
