#!/usr/bin/env bash
# Usage: scripts/mutation-runs.sh
#
# Prints where the time of the local mutation runs went, over every run
# recorded in any worktree of this repository: by project and phase, what
# measured nothing new, what ran whole and why, the files that cost the most,
# and the state of the machine.
#
# scripts/mutation-changed.sh and scripts/ui-mutation-changed.sh record each
# local run under the common git directory; nothing is ever committed. The last
# line names the folder. The fields are Anichron.Tools.Stryker.Runs.MutationRun,
# the report Anichron.Tools.MutationRuns (src/Anichron.Tools), run by
# scripts/tools.sh.
#
# Exit 0: printed. Exit 1: git or the tool's build failed. Exit 2: usage.
# A signal's code: scripts/tools.sh.
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
exec "$here/tools.sh" mutation-runs "$@"
