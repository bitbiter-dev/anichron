#!/usr/bin/env bash
# Usage: scripts/ui-mutation-changed.sh [--base <ref>] [--pr <number>] [--all] [--print]
#        scripts/ui-mutation-changed.sh --setup | --fingerprint | --artifacts [--pr <number>]
#
# Runs StrykerJS over the UI's whole mutation scope (src/Anichron.UI) in
# incremental mode: a mutant whose code and covering tests are unchanged since
# the baseline (reports/stryker-incremental.json) keeps its recorded result.
# The commit the baseline was measured on sits next to it
# (reports/stryker-incremental.commit), with the fingerprint of the measurement
# setup its results hold (reports/stryker-incremental.setup).
#   - No UI file changed since the merge-base with <ref> (default
#     origin/master; committed, staged, unstaged, untracked, deleted): nothing
#     to mutate, exit 0.
#   - A local baseline whose commit is unknown is discarded. Without a local
#     baseline, one is seeded from master (scripts/ui-mutation-seed.sh);
#     without one, every mutant runs. --pr seeds from that pull request's own
#     run first (ui-mutation-seed.sh --pr), and a run that writes no baseline
#     then leaves none in reports/.
#   - Otherwise an incremental run, also when the measurement setup (the
#     `setup` list in ui-mutation-lib.sh, printed by --setup) changed since the
#     baseline's commit: it says so, and the master push re-measures every
#     mutant (scripts/ui-mutation-promote.sh).
# --all runs every mutant regardless (--force) and writes a fresh baseline.
# What a run records, and the lock it runs under: run_stryker in
# ui-mutation-lib.sh.
#   --print        prints the Stryker arguments instead of running it.
#   --setup        prints the measurement setup's files.
#   --fingerprint  prints HEAD's setup fingerprint.
#   --artifacts    prints the artifact names, as name=value lines for
#                  $GITHUB_OUTPUT: incremental (master's baseline), pr (a
#                  passing PR run's file, by HEAD's tree), plan (a split
#                  run's plan), shard (a split run's shard, before its
#                  number) and, with a --pr other than 0, run (that PR's
#                  runs). Workflows and scripts take them from here.
#
# CI splits a pull request's run and a full sweep over jobs instead:
# ui-mutation-plan.sh, ui-mutation-shard.sh and ui-mutation-merge.sh.
# See docs/mutation-testing.md, "The UI".
set -euo pipefail

base='origin/master'
all=false
print=false
mode=run
pr=''

while [ "$#" -gt 0 ]; do
  case "$1" in
    --base) base="${2:?--base needs a ref}"; shift 2 ;;
    --pr) pr="${2:?--pr needs a number}"; shift 2 ;;
    --all) all=true; shift ;;
    --print) print=true; shift ;;
    --setup) mode=setup; shift ;;
    --fingerprint) mode=fingerprint; shift ;;
    --artifacts) mode=artifacts; shift ;;
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done
[ "$pr" != 0 ] || pr=''

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=scripts/ui-mutation-lib.sh
source "$here/ui-mutation-lib.sh"

case "$mode" in
  setup) printf '%s\n' "${setup[@]}"; exit 0 ;;
  fingerprint) fingerprint HEAD; exit 0 ;;
  artifacts)
    echo 'incremental=ui-mutation-incremental'
    echo "pr=ui-mutation-pr-$(git rev-parse 'HEAD^{tree}')"
    echo 'plan=ui-mutation-plan'
    echo 'shard=ui-mutation-shard-'
    [ -z "$pr" ] || echo "run=ui-mutation-run-$pr"
    exit 0 ;;
esac

args=()
drift=''
commit=''
if $all; then
  args=(--force)
else
  find_merge_base
  if [ -z "$(changed_since "$merge_base" src/Anichron.UI)" ]; then
    echo "nothing changed under src/Anichron.UI since $base; nothing to mutate"
    exit 0
  fi
  seed_baseline
  note_drift
fi

if $print; then
  [ "${#args[@]}" -eq 0 ] || printf '%s\n' "${args[@]}"
  exit 0
fi

run_stryker "${args[@]+"${args[@]}"}"
$written || [ -z "$pr" ] || rm -f "$ui"/reports/stryker-incremental.*
exit "$status"
