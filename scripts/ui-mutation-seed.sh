#!/usr/bin/env bash
# Usage: scripts/ui-mutation-seed.sh [--pr <number>]
#
# Downloads the UI's incremental baseline from master: of the artifacts
# `ui-mutation-incremental` uploaded by master runs, the one whose commit (the
# run's head_sha) is the newest ancestor of HEAD. It lands in
# src/Anichron.UI/reports/stryker-incremental.json, its commit in
# stryker-incremental.commit, and the commit is printed.
#
# --pr seeds first from the pull request's own newest run, the artifact
# `ui-mutation-run-<number>`, passed or failed. That run is skipped when it
# started before the `ui-mutation-incremental` of the newest weekly full run
# (mutation-divergence.yml) that has one, or when it cannot be checked or fetched;
# master's baseline then seeds as above. Prints `<source> <commit>`: source
# `pr`, `master`, `weekly` (the PR's run predates the weekly full run), or
# `unchecked` (it cannot be checked or fetched). The
# PR's commit is its run's head_sha, empty when this checkout lacks it.
# Exit 1: no such artifact, or it cannot be fetched (needs `gh`).
set -euo pipefail

pr=''
while [ "$#" -gt 0 ]; do
  case "$1" in
    --pr) pr="${2:?--pr needs a number}"; shift 2 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done

root=$(git rev-parse --show-toplevel)
reports="$root/src/Anichron.UI/reports"
artifact='ui-mutation-incremental'

seed=$(mktemp -d "${TMPDIR:-/tmp}/ui-mutation-seed.XXXXXXXX")
trap 'rm -rf "$seed"' EXIT

api() { gh api "repos/{owner}/{repo}/$1" 2>/dev/null; }

# Unzips artifact <id> and moves its file into reports/, with <commit> beside it.
take() {
  rm -f "$seed/stryker-incremental.json"
  api "actions/artifacts/$1/zip" >"$seed/baseline.zip" \
    && unzip -qo "$seed/baseline.zip" -d "$seed" && [ -f "$seed/stryker-incremental.json" ] \
    || return 1
  mkdir -p "$reports"
  mv "$seed/stryker-incremental.json" "$reports/stryker-incremental.json"
  if [ -n "$2" ]; then
    echo "$2" >"$reports/stryker-incremental.commit"
  else
    rm -f "$reports/stryker-incremental.commit"
  fi
}

master=$(api "actions/artifacts?name=$artifact&per_page=100" | jq -c '[.artifacts[] | select(.expired | not)]' 2>/dev/null || echo '[]')

source=master
if [ -n "$pr" ]; then
  run=$(api "actions/artifacts?name=ui-mutation-run-$pr&per_page=100" \
    | jq -r '[.artifacts[] | select(.expired | not)] | sort_by(.created_at) | last // empty
        | "\(.id) \(.workflow_run.id) \(.workflow_run.head_sha)"' 2>/dev/null || true)
  if [ -n "$run" ]; then
    read -r run_artifact run_id run_sha <<<"$run"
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
      else
        git -C "$root" cat-file -e "$run_sha^{commit}" 2>/dev/null || run_sha=''
        if take "$run_artifact" "$run_sha"; then
          echo "pr $run_sha"
          exit 0
        fi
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
take "$best_id" "$best" || exit 1

if [ -n "$pr" ]; then
  echo "$source $best"
else
  echo "$best"
fi
