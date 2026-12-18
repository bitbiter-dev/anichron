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
# unreadable workflow, no `gate` job, a job in <needs-json> the workflow does not
# define, a job reading the backend output without `changes` in its needs, or a
# job that runs on a pull request yet the `gate` job's needs do not reach.
#
# Reached: a job in the gate's needs, or one a reached job needs (whose result
# that job checks, as `mutation` checks its planner and projects). Not required:
#   - a job whose job-level `if` tests github.event_name only for events other
#     than pull_request, with no `||`;
#   - a job that needs such a job, unless its `if` calls always(), cancelled()
#     or failure();
#   - the gate, and any job that needs it, directly or not;
#   - a job with job-level `continue-on-error: true`, the opt-out for a job
#     that reports without gating.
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
if ! jobs=$(yq -o=json '.jobs // {} | map_values({"if": ((.if // "") | tostring), "needs": ([.needs // []] | flatten), "opted_out": (.["continue-on-error"] == true)})' "$workflow" 2>&1); then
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
if ! jq -e 'has("gate")' >/dev/null <<<"$jobs"; then
  misconfigured+=("$workflow has no gate job")
fi
while IFS= read -r job; do
  [ -z "$job" ] || misconfigured+=("job '$job' runs on pull requests but the gate's needs do not reach it; add it to the gate's needs, or set continue-on-error: true if it never gates")
done < <(jq -r '
  def other_events:
    test("github\\.event_name\\s*(==\\s*[\"'"'"'](push|schedule|workflow_dispatch|release)[\"'"'"']|!=\\s*[\"'"'"']pull_request[\"'"'"'])")
    and (test("==\\s*[\"'"'"']pull_request[\"'"'"']") | not)
    and (contains("||") | not);
  . as $jobs
  | ($jobs | keys) as $names
  | select($jobs | has("gate"))
  | reduce range(0; $names | length) as $_ ({after: {gate: true}, reached: {gate: true}, skipped: {}};
      reduce $names[] as $name (.;
        $jobs[$name] as $job
        | . as $s | (if any($job.needs[]; $s.after[.]) then .after[$name] = true else . end)
        | . as $s | (if ($job.if | other_events)
            or (($job.if | test("(always|cancelled|failure)\\(\\)") | not) and any($job.needs[]; $s.skipped[.]))
            then .skipped[$name] = true else . end)
        | if .reached[$name] then reduce $job.needs[] as $need (.; .reached[$need] = true) else . end))
  | . as $s
  | $names[]
  | select(($s.reached[.] or $s.after[.] or $s.skipped[.] or $jobs[.].opted_out) | not)
' <<<"$jobs")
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
