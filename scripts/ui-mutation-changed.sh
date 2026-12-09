#!/usr/bin/env bash
# Usage: scripts/ui-mutation-changed.sh [--base <ref>] [--pr <number>] [--all] [--print | --setup | --fingerprint | --artifacts]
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
#     then leaves none in reports/, so CI uploads only what this run measured.
#   - Otherwise an incremental run, also when the measurement setup (the
#     `setup` list below, printed by --setup) changed since the baseline's
#     commit: it says so, and the master push re-measures every mutant
#     (scripts/ui-mutation-promote.sh).
# --all runs every mutant regardless (--force) and writes a fresh baseline.
# A run that writes the baseline records HEAD and its setup; the seed's commit
# and setup when the setup changed since the seed; nothing when the setup
# differs from HEAD. Stryker runs under the heavy lock (scripts/with-lock.sh),
# after clearing sandboxes an aborted run left behind (its static-leaks
# reporter exits mid-run).
#   --print        prints the Stryker arguments instead of running it.
#   --setup        prints the measurement setup's files.
#   --fingerprint  prints HEAD's setup fingerprint.
#   --artifacts    prints the artifact names, as name=value lines for
#                  $GITHUB_OUTPUT: incremental (master's baseline), pr (a
#                  passing PR run's file, by HEAD's tree) and, with --pr, run
#                  (that PR's runs). Workflows and scripts take them from here.
#
# See docs/mutation-testing.md, "The UI".
set -euo pipefail

base='origin/master'
all=false
print=false
setup_only=false
fingerprint_only=false
artifacts_only=false
pr=''

while [ "$#" -gt 0 ]; do
  case "$1" in
    --base) base="${2:?--base needs a ref}"; shift 2 ;;
    --pr) pr="${2:?--pr needs a number}"; shift 2 ;;
    --all) all=true; shift ;;
    --print) print=true; shift ;;
    --setup) setup_only=true; shift ;;
    --fingerprint) fingerprint_only=true; shift ;;
    --artifacts) artifacts_only=true; shift ;;
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root=$(git rev-parse --show-toplevel)
ui="$root/src/Anichron.UI"
baseline="$ui/reports/stryker-incremental.json"
commit_file="$ui/reports/stryker-incremental.commit"
setup_file="$ui/reports/stryker-incremental.setup"
setup=(src/Anichron.UI/stryker.config.json src/Anichron.UI/vite.config.ts src/Anichron.UI/package.json src/Anichron.UI/pnpm-lock.yaml)
cd "$root"

fingerprint() { git ls-tree "$1" -- "${setup[@]}" | git hash-object --stdin; }

if $setup_only; then
  printf '%s\n' "${setup[@]}"
  exit 0
fi
if $fingerprint_only; then
  fingerprint HEAD
  exit 0
fi
if $artifacts_only; then
  echo 'incremental=ui-mutation-incremental'
  echo "pr=ui-mutation-pr-$(git rev-parse 'HEAD^{tree}')"
  [ -z "$pr" ] || echo "run=ui-mutation-run-$pr"
  exit 0
fi

args=()
drift=''
if $all; then
  args=(--force)
else
  if ! merge_base=$(git merge-base "$base" HEAD 2>/dev/null); then
    echo "cannot find a merge-base with '$base'; fetch it or pass --base <ref>" >&2
    exit 2
  fi

  changed=$(
    {
      git diff --name-only "$merge_base" -- src/Anichron.UI
      git ls-files --others --exclude-standard -- src/Anichron.UI
    } | sed 's#^src/Anichron.UI/##' | sort -u
  )

  if [ -z "$changed" ]; then
    echo "nothing changed under src/Anichron.UI since $base; nothing to mutate"
    exit 0
  fi

  commit=''
  if [ -f "$baseline" ]; then
    commit=$(cat "$commit_file" 2>/dev/null || true)
    if [ -z "$commit" ] || ! git cat-file -e "$commit^{commit}" 2>/dev/null; then
      echo "discarding the local baseline; the commit it was measured on is unknown"
      rm -f "$ui"/reports/stryker-incremental.*
      commit=''
    fi
  fi

  if [ ! -f "$baseline" ]; then
    seeded=$("$here/ui-mutation-seed.sh" ${pr:+--pr "$pr"}) || seeded=''
    if [ -n "$pr" ]; then
      read -r source commit <<<"$seeded"
    else
      source=master commit=$seeded
    fi
    if [ -z "$seeded" ]; then
      commit=''
      echo "no incremental baseline from master; every mutant runs"
    elif [ "$source" = pr ] && [ -z "$commit" ]; then
      echo "seeded the incremental baseline from the PR's run, measured under this setup on a commit this checkout lacks"
    elif [ "$source" = pr ]; then
      echo "seeded the incremental baseline from the PR's run at $commit"
    elif [ "$source" = setup ]; then
      echo "the PR's run was measured under another setup; seeded the incremental baseline from master's artifact at $commit"
    elif [ "$source" = weekly ]; then
      echo "the PR's run predates the weekly full run; seeded the incremental baseline from master's artifact at $commit"
    elif [ "$source" = unchecked ]; then
      echo "the PR's run cannot be checked or fetched; seeded the incremental baseline from master's artifact at $commit"
    else
      echo "seeded the incremental baseline from master's artifact at $commit"
    fi
  fi

  if [ -n "$commit" ]; then
    drift=$(
      {
        git diff --name-only "$commit" -- "${setup[@]}"
        git ls-files --others --exclude-standard -- "${setup[@]}"
      } | sed 's#^src/Anichron.UI/##' | sort -u
    )
    if [ -n "$drift" ]; then
      echo "the measurement setup changed since the baseline's commit: $(tr '\n' ' ' <<<"$drift" | sed 's/ $//'); incremental here, the master push re-measures every mutant"
    fi
  fi
fi

if $print; then
  [ "${#args[@]}" -eq 0 ] || printf '%s\n' "${args[@]}"
  exit 0
fi

stamp=$(mktemp "${TMPDIR:-/tmp}/ui-mutation-stamp.XXXXXXXX")
trap 'rm -f "$stamp"' EXIT
touch -t 197001010001 "$stamp"
[ ! -f "$baseline" ] || touch -t 197001010000 "$baseline"

status=0
(
  cd "$ui"
  "$here/with-lock.sh" heavy sh -c 'rm -rf "$1" && shift && exec "$@"' sh \
    "$(jq -r '.tempDirName // ".stryker-tmp"' stryker.config.json)" \
    pnpm exec stryker run "${args[@]+"${args[@]}"}"
) || status=$?

if [ "$baseline" -nt "$stamp" ]; then
  if [ -n "$(git status --porcelain -- "${setup[@]}")" ]; then
    rm -f "$commit_file" "$setup_file"
  elif [ -n "$drift" ]; then
    echo "$commit" >"$commit_file"
    fingerprint "$commit" >"$setup_file"
  else
    git rev-parse HEAD >"$commit_file"
    fingerprint HEAD >"$setup_file"
  fi
elif [ -n "$pr" ]; then
  rm -f "$ui"/reports/stryker-incremental.*
fi
exit "$status"
