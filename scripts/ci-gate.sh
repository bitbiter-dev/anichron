#!/usr/bin/env bash
# Usage: ci-gate.sh <event-name> <needs-json> [workflow]
#
# Exits 0 when every job in <needs-json> (the gate's `toJSON(needs)`) succeeded,
# or was skipped as its job-level `if` in <workflow> (default
# .github/workflows/ci.yml, read with yq) allows:
#   - one that requires github.event_name == 'pull_request', on another event;
#   - one that requires needs.changes.outputs.backend == 'true', when the
#     `changes` job (scripts/changed-areas.sh) reported `backend` as "false";
#   - any job but `changes`, when `changes` reported `tested` as "true"
#     (scripts/tested-on-pr.sh).
# Anything else exits 1 and names each job at fault. Exit 2: bad arguments, an
# unreadable workflow, a job in <needs-json> the workflow does not define, or a
# job reading the backend output without `changes` in its needs.
set -euo pipefail

usage() {
  echo 'usage: ci-gate.sh <event-name> <needs-json> [workflow]' >&2
  exit 2
}

[ "$#" -ge 2 ] && [ "$#" -le 3 ] || usage
event="$1"
needs="$2"
workflow="${3:-$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/.github/workflows/ci.yml}"

if ! jq -e 'type == "object"' >/dev/null 2>&1 <<<"$needs"; then
  echo 'needs is not a JSON object' >&2
  exit 2
fi
if [ "$(jq 'length' <<<"$needs")" -eq 0 ]; then
  echo 'needs lists no jobs; the gate would pass vacuously' >&2
  exit 2
fi

# Each job's `if` as a string and its needs as a list, whatever the YAML style.
if ! jobs=$(yq -o=json '.jobs // {} | map_values({"if": ((.if // "") | tostring), "needs": ([.needs // []] | flatten)})' "$workflow" 2>&1); then
  printf 'cannot read %s: %s\n' "$workflow" "$jobs" >&2
  exit 2
fi

pr_only="github\\.event_name\\s*==\\s*['\"]pull_request['\"]"
backend="needs\\.changes\\.outputs\\.backend\\s*==\\s*['\"]true['\"]"
rules=$(jq --arg pr_only "$pr_only" --arg backend "$backend" 'map_values({
  pr_only: (.if | test($pr_only)),
  backend: (.if | test($backend)),
  needs_changes: (.needs | index("changes") != null)
})' <<<"$jobs")

misconfigured=()
while IFS= read -r job; do
  [ -z "$job" ] || misconfigured+=("job '$job' is in needs but not in $workflow")
done < <(jq -r --argjson rules "$rules" 'keys[] | select(in($rules) | not)' <<<"$needs")
while IFS= read -r job; do
  [ -z "$job" ] || misconfigured+=("job '$job' reads needs.changes.outputs.backend but does not need 'changes'")
done < <(jq -r 'to_entries[] | select(.value.backend and (.value.needs_changes | not)) | .key' <<<"$rules")
if [ "${#misconfigured[@]}" -gt 0 ]; then
  printf '%s\n' "${misconfigured[@]}" >&2
  exit 2
fi

blocked=$(jq -r --arg event "$event" --argjson rules "$rules" '
  (.changes.outputs.backend == "false") as $backend_unchanged
  | (.changes.outputs.tested == "true") as $tested
  | to_entries[]
  | .key as $job
  | $rules[$job] as $rule
  | select(
      .value.result != "success"
      and ((.value.result == "skipped" and $event != "pull_request" and $rule.pr_only) | not)
      and ((.value.result == "skipped" and $backend_unchanged and $rule.backend) | not)
      and ((.value.result == "skipped" and $tested and $job != "changes") | not)
    )
  | "\(.key): \(.value.result)"
' <<<"$needs")

jq -r 'to_entries[] | "\(.key): \(.value.result)"' <<<"$needs"

if [ -n "$blocked" ]; then
  echo
  echo 'blocked by:' >&2
  printf '  %s\n' "$blocked" >&2
  exit 1
fi
