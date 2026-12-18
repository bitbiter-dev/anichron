#!/usr/bin/env bash
# Tests for ci-gate.sh. Run: scripts/ci-gate.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/ci-gate.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/ci-gate-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

# The jobs the gate needs: `checks` and `ui` skip with the backend, `docker`
# and `docker-worker` only run on a pull request, `mutation` always runs.
workflow="$work/ci.yml"
cat >"$workflow" <<'YAML'
jobs:
  changes:
    runs-on: ubuntu-latest
  checks:
    needs: changes
    if: needs.changes.outputs.backend == 'true' && needs.changes.outputs.tested != 'true'
  ui:
    needs: [changes]
    if: needs.changes.outputs.tested != 'true' # needs.changes.outputs.backend == 'true'
  mutation:
    runs-on: ubuntu-latest
  docker:
    if: >-
      ${{ github.event_name == 'pull_request' || (github.event_name == 'workflow_dispatch' && !inputs.push) }}
  docker-worker:
    needs:
      - changes
    if: ${{ needs.changes.outputs.backend == "true" && github.event_name == "pull_request" }}
  gate:
    needs: [changes, checks, ui, mutation, docker, docker-worker]
YAML

gate() { "$script" "$1" "$2" "$workflow"; }

needs() {
  local json='{' sep='' pair
  for pair in "$@"; do
    json+="$sep\"${pair%%=*}\":{\"result\":\"${pair#*=}\",\"outputs\":{}}"
    sep=','
  done
  printf '%s}' "$json"
}

# needs_with_changes <changes-result> <changes-outputs-json> [job=result ...]
needs_with_changes() {
  local result="$1" outputs="$2"; shift 2
  local rest
  rest=$(needs "$@")
  printf '{"changes":{"result":"%s","outputs":%s},%s' "$result" "$outputs" "${rest#\{}"
}

echo "pull requests"

assert_passes 'every job succeeded' \
  gate pull_request "$(needs checks=success mutation=success docker=success)"
assert_fails 'a failed job blocks' 'mutation: failure' \
  gate pull_request "$(needs checks=success mutation=failure docker=success)"
assert_fails 'a cancelled job blocks' 'checks: cancelled' \
  gate pull_request "$(needs checks=cancelled mutation=success docker=success)"
assert_fails 'a skipped job blocks' 'mutation: skipped' \
  gate pull_request "$(needs checks=success mutation=skipped docker=success)"
assert_fails 'a skipped pull-request-only job blocks on a pull request' 'docker: skipped' \
  gate pull_request "$(needs checks=success mutation=success docker=skipped)"
assert_fails 'every blocking job is named, not only the first' 'mutation: failure' \
  gate pull_request "$(needs checks=failure mutation=failure docker=success)"

echo "pushes"

assert_passes 'a skipped pull-request-only job passes outside a pull request' \
  gate push "$(needs checks=success mutation=success docker=skipped)"
assert_passes 'a pull-request-only job that ran and succeeded still passes' \
  gate workflow_dispatch "$(needs checks=success mutation=success docker=success)"
assert_fails 'a failed pull-request-only job blocks outside a pull request' 'docker: failure' \
  gate push "$(needs checks=success mutation=success docker=failure)"
assert_fails 'a skipped job that is not pull-request-only blocks outside a pull request' 'mutation: skipped' \
  gate push "$(needs checks=success mutation=skipped docker=skipped)"

echo "backend jobs"

ui_only='{"backend":"false"}'
backend_changed='{"backend":"true"}'

assert_passes 'a skipped backend job passes when the backend is unchanged' \
  gate pull_request "$(needs_with_changes success "$ui_only" checks=skipped ui=success docker-worker=skipped)"
assert_fails 'a skipped backend job blocks when the backend changed' 'checks: skipped' \
  gate pull_request "$(needs_with_changes success "$backend_changed" checks=skipped ui=success)"
assert_fails 'a cancelled backend job blocks even when the backend is unchanged' 'checks: cancelled' \
  gate pull_request "$(needs_with_changes success "$ui_only" checks=cancelled ui=success)"
assert_fails 'a failed backend job blocks even when the backend is unchanged' 'checks: failure' \
  gate pull_request "$(needs_with_changes success "$ui_only" checks=failure ui=success)"
assert_fails 'a backend condition in a trailing comment does not count' 'ui: skipped' \
  gate pull_request "$(needs_with_changes success "$ui_only" checks=skipped ui=skipped)"
assert_fails 'a failed change detection blocks' 'changes: failure' \
  gate pull_request "$(needs_with_changes failure '{}' checks=skipped ui=success)"
assert_fails 'a change detection with no backend output counts as a backend change' 'checks: skipped' \
  gate pull_request "$(needs_with_changes success '{}' checks=skipped ui=success)"
assert_passes 'a backend job that is also pull-request-only may skip on a push' \
  gate push "$(needs_with_changes success "$backend_changed" checks=success docker-worker=skipped)"
assert_fails 'a skipped backend job blocks on a push, where the backend always counts as changed' 'checks: skipped' \
  gate push "$(needs_with_changes success "$backend_changed" checks=skipped)"

echo "tested pushes"

tested='{"backend":"true","tested":"true"}'

assert_passes 'every skipped job passes on a push whose tree its pull request tested' \
  gate push "$(needs_with_changes success "$tested" checks=skipped ui=skipped mutation=skipped)"
assert_fails 'a failed job still blocks on a tested push' 'ui: failure' \
  gate push "$(needs_with_changes success "$tested" checks=skipped ui=failure)"
assert_fails 'a skipped change detection blocks even when tested' 'changes: skipped' \
  gate push "$(needs_with_changes skipped "$tested" checks=skipped)"
assert_fails 'a tested output other than "true" allows no skip' 'ui: skipped' \
  gate push "$(needs_with_changes success '{"backend":"true","tested":"false"}' ui=skipped)"

echo "misconfiguration"

assert_exit 'a job the workflow does not define is refused' 2 "job 'chekcs' is in needs but not in $workflow" \
  gate pull_request "$(needs checks=success chekcs=success)"
cat >"$work/no-changes.yml" <<'YAML'
jobs:
  changes: {}
  checks: {if: "needs.changes.outputs.backend == 'true'"}
YAML
assert_exit 'a backend job without changes in its needs is refused' 2 "job 'checks' reads needs.changes.outputs.backend but does not need 'changes'" \
  "$script" pull_request "$(needs checks=success)" "$work/no-changes.yml"
assert_exit 'a workflow that cannot be read is refused' 2 'cannot read' \
  "$script" pull_request "$(needs checks=success)" "$work/missing.yml"
printf 'jobs: [unclosed\n' >"$work/broken.yml"
assert_exit 'a workflow that is not YAML is refused' 2 'cannot read' \
  "$script" pull_request "$(needs checks=success)" "$work/broken.yml"
assert_exit 'an empty needs object is refused' 2 'no jobs' gate push '{}'
assert_exit 'input that is not JSON is refused' 2 'not a JSON object' gate push 'not json'
assert_exit 'a missing event name is refused' 2 'usage' "$script"
assert_exit 'a fourth argument is refused' 2 'usage' "$script" push "$(needs checks=success)" "$workflow" extra

echo "the real workflow"

real="$here/../.github/workflows/ci.yml"
all=$(yq -o=json '.jobs.gate.needs | map({"key": ., "value": {"result": "success", "outputs": {}}}) | from_entries' "$real")
assert_passes 'the gate passes ci.yml with every needed job succeeded' "$script" pull_request "$all" "$real"
assert_passes 'and reads ci.yml by default' "$script" push "$all"

finish_tests
