#!/usr/bin/env bash
# Usage: scripts/hands-on.sh [check | floor | status [<commit>] | ask <check id>... | verify ... | record ...]
#   verify [<report>] [--all]
#   record <report> <id> <answeredAt> <issue>
#   record <report> <id> <answeredAt> dropped <reason>
#
# The hands-on wizard: runs the hands-on checks of tools/hands-on/
# (its README.md) on one device against the running testbed
# (scripts/testbed.sh) and writes their report. How a run goes:
# Anichron.Tools.HandsOn.Wizard (src/Anichron.Tools), run by scripts/tools.sh.
#
# `check` validates the index and the area files. `floor` prints, as JSON, what the finished
# reports of the ios-floor-simulator say of each commit they were answered on:
# its blocking checks with a finding, and those with no answer (Floor, beside the
# wizard). The release wizard reads it. `status` prints, as Markdown, each
# device's blocking checks that have not passed, judged against the checks at
# the commit, by default the fetched origin/master (BlockingStatus, beside the
# wizard). `ask` starts a run of the named checks alone. `verify` asks the
# findings of a report again, by default of the picked device's latest run, and
# lists those it doesn't ask with the reason; `--all` asks them whatever became
# of their issues, and works without GitHub. Which are asked:
# Anichron.Tools.HandsOn.FindingSorter. `record` writes on a finding's result,
# named by its id and its `answeredAt`, the issue it became or why it was
# dropped; /hands-on-report calls it.
#
# Its HANDS_ON_* settings and their defaults are HandsOnTool's.
#
# Exit: 0 done or stopped; 1 invalid checks, a failed step or reset,
# or the tool did not build; 2 usage; 3 `status` lists a check; a signal's code (scripts/tools.sh).
set -euo pipefail

case "${1:-}" in
  -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
esac

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
exec "$here/tools.sh" hands-on "$@"
