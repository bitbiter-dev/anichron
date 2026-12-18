#!/usr/bin/env bash
# Usage: scripts/hands-on.sh [check]
#
# The hands-on wizard: walks the maintainer through the hands-on checks in
# tools/hands-on/checks.json (tools/hands-on/README.md) on one device, against
# the running testbed (scripts/testbed.sh), and writes the run's report to
# testbed/reports/<device>/<started, UTC>.json, its logs and images to the
# folder beside it named for the report.
#
# A run asks for the device; when that device has an unfinished report, it
# resumes it at its next unanswered check, with its scope. Otherwise it has the
# testbed pull the latest build and offers to reload onto it, then asks for the
# scope (blocking, all, or since-last: checks whose latest answer on the device
# was issue or skip, or that no report on it answered) and the OS and browser
# versions.
#
# Each area opens with its summary and the state to start in; then the wizard
# runs its setup, asks each check and ends with "Anything else?". Each prompt
# shows its keys. An issue or note takes dragged-in images, moved into the
# report's folder, and every answer but ok saves the testbed's logs from when
# the check was shown. The reset of an area whose setup ran runs at its end
# and on every exit. The report is written after every answer and undo.
#
# `check` validates the checks file. The testbed commands a check may run are
# the ones `scripts/testbed.sh arities` lists.
#
# HANDS_ON_CHECKS, HANDS_ON_REPORTS and HANDS_ON_TESTBED override the checks
# file, the reports folder and testbed.sh, a relative path from the
# repository's root; HANDS_ON_TICK the timer's tick in seconds (default 1).
#
# Exit: 0 done or stopped; 1 an invalid checks file, a failed step or reset,
# or the tool did not build; 2 usage; 130 Ctrl-C, 143 TERM, 129 HUP.
#
# The logic is Wizard in Anichron.Tools.HandsOn (src/Anichron.Tools), built by
# scripts/tools-build.sh.
set -euo pipefail

case "${1:-}" in
  -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
esac

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
tool=$("$here/tools-build.sh")
exec dotnet "$tool" hands-on "$@"
