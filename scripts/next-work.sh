#!/usr/bin/env bash
# Usage: scripts/next-work.sh [--release <label>]... [--milestone <title>]...
#                             [--table <name>]...
#
# Prints the /next-work report (.claude/skills/next-work/SKILL.md) as
# markdown: the open issues, classified, ranked and put in tables.
#
# --release and --milestone keep only issues with that label or milestone, in
# every table but High priority and in Also noted. --table names the tables
# printed, by the names in Anichron.Tools.NextWork.Report.Sections (noted
# prints only Also noted); High priority, when it has an issue, is always
# printed. Each filter may repeat; values of one filter are alternatives. An
# issue in progress is in no table.
#
# The rules are Anichron.Tools.NextWork (src/Anichron.Tools), run by
# scripts/tools.sh.
#
# Exit 0: printed. Exit 1: gh, git, a script, or the tool's build failed.
# Exit 2: usage.
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
exec "$here/tools.sh" next-work "$@"
