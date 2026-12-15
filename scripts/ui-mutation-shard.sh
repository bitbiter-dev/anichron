#!/usr/bin/env bash
# Usage: scripts/ui-mutation-shard.sh <shard> <plan>
#
# Runs shard <shard> of a plan from ui-mutation-plan.sh, on the baseline as
# it is in reports/, its commit unknown or not; a `full` plan's shard drops
# any baseline and runs every mutant (--force). Shard 2 runs on exactly the
# plan's `split`, shard 1 on the mutate list without those files, a single
# shard on the list. The only script that narrows StrykerJS (--mutate), to
# whole files: it refuses a `split` entry that is not an existing file the
# list takes (ui-mutation-scope.mjs), any entry with a comma, a plan made
# under another mutate list, and a shard the plan does not list.
# A run that writes no baseline leaves none and exits with Stryker's status;
# one that writes it exits 0, since the merged report is the gate
# (ui-mutation-merge.sh).
#
# See docs/mutation-testing.md, "The UI".
set -euo pipefail

[ "$#" -eq 2 ] || { echo 'usage: scripts/ui-mutation-shard.sh <shard> <plan>' >&2; exit 2; }
shard="$1"
case "$2" in /*) plan="$2" ;; *) plan="$PWD/$2" ;; esac

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=scripts/ui-mutation-lib.sh
source "$here/ui-mutation-lib.sh"

# Checks the plan for shard $shard and sets args to the shard's narrowing.
shard_args() {
  local count entry outside mutate=() split=()
  [ -f "$plan" ] || refuse "no plan at $plan"
  count=$(jq '.shards | length' "$plan")
  [[ "$shard" =~ ^[0-9]+$ ]] && [ "$shard" -ge 1 ] && [ "$shard" -le "$count" ] \
    || refuse "shard $shard is not one of the plan's $count"
  jq -e --slurpfile config "$ui/stryker.config.json" '.mutate == $config[0].mutate' "$plan" >/dev/null \
    || refuse "the plan was made under another mutate list than stryker.config.json's"
  mapfile -t mutate < <(jq -r '.mutate[]' "$plan")
  mapfile -t split < <(jq -r '.split[]' "$plan")
  [ "$count" -eq 1 ] || [ "${#split[@]}" -gt 0 ] || refuse "the plan splits no file off for shard 2"
  for entry in "${mutate[@]}" "${split[@]+"${split[@]}"}"; do
    [[ "$entry" != *,* ]] || refuse "the mutate entry $entry holds a comma, which a narrowed list cannot carry"
  done
  for entry in "${split[@]+"${split[@]}"}"; do
    if [[ ! "$entry" =~ ^[A-Za-z0-9._/-]+$ || "$entry" == /* || "/$entry/" == */../* ]] || [ ! -f "$ui/$entry" ]; then
      refuse "shard 2's entry $entry is not the path of an existing file"
    fi
  done
  outside=$(out_of_scope "${split[@]+"${split[@]}"}")
  [ -z "$outside" ] || refuse "shard 2's entries $(tr '\n' ' ' <<<"$outside" | sed 's/ $//') are outside the mutate list"
  if jq -e '.full == true' "$plan" >/dev/null; then
    rm -f "$ui"/reports/stryker-incremental.*
    args=(--force)
  fi
  if [ "$count" -eq 2 ] && [ "$shard" -eq 2 ]; then
    args+=(--mutate "$(IFS=,; echo "${split[*]}")")
  elif [ "$count" -eq 2 ]; then
    args+=(--mutate "$(IFS=,; echo "${mutate[*]}"),$(printf '!%s\n' "${split[@]}" | paste -sd, -)")
  fi
}

args=()
shard_args
commit=$(cat "$commit_file" 2>/dev/null || true)
if [ -n "$commit" ] && ! git cat-file -e "$commit^{commit}" 2>/dev/null; then
  commit=''
fi
note_drift
run_stryker "${args[@]+"${args[@]}"}"
$written || rm -f "$ui"/reports/stryker-incremental.*
if [ -f "$baseline" ] && [ "$status" -ne 0 ]; then
  echo "Stryker exited $status; the merge of the shards decides the gate"
  status=0
fi
exit "$status"
