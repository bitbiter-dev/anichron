#!/usr/bin/env bash
# Usage: scripts/ui-mutation-seed.sh [--pr <number>]
#
# Artifact names come from ui-mutation-changed.sh --artifacts.
#
# Downloads the UI's incremental baseline from master: of the `incremental`
# artifacts uploaded by master runs, the one whose commit (the
# run's head_sha) is the newest ancestor of HEAD. It lands in
# src/Anichron.UI/reports/stryker-incremental.json, its commit in
# stryker-incremental.commit, and the commit is printed.
#
# --pr seeds first from the pull request's own newest run, its `run`
# artifact, passed or failed. That run is skipped when it started before the
# `incremental` artifact of the newest weekly full run
# (mutation-divergence.yml) that has one, when its setup fingerprint
# (stryker-incremental.setup) is not HEAD's (ui-mutation-changed.sh
# --fingerprint), or when it cannot be checked or fetched; master's baseline
# then seeds as above. Prints `<source> <commit>`: source `pr`, `master`,
# `weekly` (the PR's run predates the weekly full run), `setup` (it was
# measured under another setup), or `unchecked` (it cannot be checked or
# fetched). The PR's commit is the one its artifact names
# (stryker-incremental.commit), empty when this checkout lacks it.
# Exit 1: no such artifact, or it cannot be fetched (needs `gh`). Exit 2: no
# artifact names.
set -euo pipefail

pr=''
while [ "$#" -gt 0 ]; do
  case "$1" in
    --pr) pr="${2:?--pr needs a number}"; shift 2 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root=$(git rev-parse --show-toplevel)
reports="$root/src/Anichron.UI/reports"
names=$("$here/ui-mutation-changed.sh" --artifacts ${pr:+--pr "$pr"})
name_of() { sed -n "s/^$1=//p" <<<"$names"; }
artifact=$(name_of incremental)
[ -n "$artifact" ] || { echo 'ui-mutation-changed.sh --artifacts named no incremental artifact' >&2; exit 2; }

seed=$(mktemp -d "${TMPDIR:-/tmp}/ui-mutation-seed.XXXXXXXX")
trap 'rm -rf "$seed"' EXIT

api() { gh api "repos/{owner}/{repo}/$1" 2>/dev/null; }

# Unzips artifact <id> into $seed/<id>/.
fetch() {
  mkdir -p "$seed/$1"
  api "actions/artifacts/$1/zip" >"$seed/$1.zip" \
    && unzip -qo "$seed/$1.zip" -d "$seed/$1" && [ -f "$seed/$1/stryker-incremental.json" ]
}

# Moves fetched artifact <id>'s file into reports/, with <commit> beside it.
place() {
  mkdir -p "$reports"
  mv "$seed/$1/stryker-incremental.json" "$reports/stryker-incremental.json"
  rm -f "$reports/stryker-incremental.setup"
  if [ -n "$2" ]; then
    echo "$2" >"$reports/stryker-incremental.commit"
  else
    rm -f "$reports/stryker-incremental.commit"
  fi
}

master=$(api "actions/artifacts?name=$artifact&per_page=100" | jq -c '[.artifacts[] | select(.expired | not)]' 2>/dev/null || echo '[]')

source=master
if [ -n "$pr" ]; then
  run=$(api "actions/artifacts?name=$(name_of run)&per_page=100" \
    | jq -r '[.artifacts[] | select(.expired | not)] | sort_by(.created_at) | last // empty
        | "\(.id) \(.workflow_run.id)"' 2>/dev/null || true)
  if [ -n "$run" ]; then
    read -r run_artifact run_id <<<"$run"
    source=unchecked
    started=$(api "actions/runs/$run_id" | jq -r '.run_started_at // empty' 2>/dev/null || true)
    if [ -n "$started" ] && weekly=$(api 'actions/workflows/mutation-divergence.yml/runs?per_page=20' \
      | jq -r '.workflow_runs[].id' 2>/dev/null); then
      cutoff=''
      for id in $weekly; do
        cutoff=$(api "actions/runs/$id/artifacts?name=$artifact" \
          | jq -r '[.artifacts[] | select(.expired | not) | .created_at] | max // empty' 2>/dev/null || true)
        [ -z "$cutoff" ] || break
      done
      if [ -n "$cutoff" ] && [[ "$started" < "$cutoff" ]]; then
        source=weekly
      elif fetch "$run_artifact"; then
        run_setup=$(cat "$seed/$run_artifact/stryker-incremental.setup" 2>/dev/null || true)
        if [ -n "$run_setup" ] && [ "$run_setup" = "$("$here/ui-mutation-changed.sh" --fingerprint)" ]; then
          run_sha=$(cat "$seed/$run_artifact/stryker-incremental.commit" 2>/dev/null || true)
          git -C "$root" cat-file -e "$run_sha^{commit}" 2>/dev/null || run_sha=''
          place "$run_artifact" "$run_sha"
          echo "pr $run_sha"
          exit 0
        fi
        source=setup
      fi
    fi
  fi
fi

best='' best_id='' best_depth=-1
while read -r id sha; do
  git -C "$root" merge-base --is-ancestor "$sha" HEAD 2>/dev/null || continue
  depth=$(git -C "$root" rev-list --count "$sha")
  if [ "$depth" -gt "$best_depth" ]; then
    best=$sha best_id=$id best_depth=$depth
  fi
done < <(jq -r '.[] | select(.workflow_run.head_branch == "master") | "\(.id) \(.workflow_run.head_sha)"' <<<"$master")

[ -n "$best" ] || exit 1
fetch "$best_id" || exit 1
place "$best_id" "$best"

if [ -n "$pr" ]; then
  echo "$source $best"
else
  echo "$best"
fi
