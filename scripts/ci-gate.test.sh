#!/usr/bin/env bash
# Tests for ci-gate.sh. Run: scripts/verify.sh script-tests scripts/ci-gate.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/ci-gate.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/ci-gate-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

# The jobs the gate needs: `checks` and `ui` skip with the backend, `docker`
# and `docker-worker` only run on a pull request or a dispatch, `mutation`
# always runs, `also-push` also runs on a push, `off-pr` never on a pull request.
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
  also-push:
    if: github.event_name == 'pull_request' || github.event_name == 'push'
  off-pr:
    if: github.event_name != 'pull_request'
  gate:
    needs: [changes, checks, ui, mutation, docker, docker-worker, also-push, off-pr]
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
assert_fails 'a skipped job whose or lets the push through blocks on a push' 'also-push: skipped' \
  gate push "$(needs also-push=skipped docker=skipped)"
assert_passes 'a job whose every part names other events may skip on a schedule' \
  gate schedule "$(needs also-push=skipped docker=skipped)"
assert_fails 'a skipped job that keeps only pull requests out blocks on a push' 'off-pr: skipped' \
  gate push "$(needs off-pr=skipped)"
assert_passes 'and may skip on a pull request' \
  gate pull_request "$(needs off-pr=skipped)"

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
  gate: {needs: [changes, checks]}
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

printf 'jobs:\n  checks: {}\n' >"$work/no-gate.yml"
assert_exit 'a workflow without a gate job is refused' 2 'has no gate job' \
  "$script" pull_request "$(needs checks=success)" "$work/no-gate.yml"

echo "required jobs"

# reach <name>: runs the gate on $work/<name>.yml, every job its gate needs succeeded.
reach() {
  local file="$work/$1.yml"
  "$script" pull_request "$(yq -o=json '.jobs.gate.needs | map({"key": ., "value": {"result": "success", "outputs": {}}}) | from_entries' "$file")" "$file"
}

cat >"$work/missing-need.yml" <<'YAML'
jobs:
  changes:
    runs-on: ubuntu-latest
  docs:
    needs: changes
    if: needs.changes.outputs.tested != 'true'
  gate:
    needs: [changes]
YAML
assert_exit 'a pull request job outside the gate is refused' 2 "job 'docs' runs on pull requests but the gate's needs do not reach it" \
  reach missing-need

cat >"$work/other-events.yml" <<'YAML'
jobs:
  ui: {}
  baseline:
    if: github.event_name == 'push' && github.ref == 'refs/heads/master'
  weekly:
    if: >-
      ${{ !cancelled()
      && github.event_name == 'schedule' }}
  pruned:
    if: github.event_name != 'pull_request'
  gate:
    needs: [ui]
YAML
assert_passes 'a job outside the gate that runs only on other events is not required' reach other-events

cat >"$work/also-pr.yml" <<'YAML'
jobs:
  ui: {}
  built:
    if: >-
      ${{ github.event_name == 'pull_request'
      || github.event_name == 'workflow_dispatch' }}
  gate:
    needs: [ui]
YAML
assert_exit 'a job that may also run on a pull request is required' 2 "job 'built'" reach also-pr

cat >"$work/either.yml" <<'YAML'
jobs:
  ui: {}
  either:
    if: github.event_name == 'push' || needs.changes.outputs.tested != 'true'
  gate:
    needs: [ui]
YAML
assert_exit 'an or beside another event is required' 2 "job 'either'" reach either

cat >"$work/step-event.yml" <<'YAML'
jobs:
  ui: {}
  stepped:
    runs-on: ubuntu-latest
    steps:
      - if: github.event_name == 'push'
        run: echo only the step
  gate:
    needs: [ui]
YAML
assert_exit 'a step-level event condition does not exclude a job' 2 "job 'stepped'" reach step-event

cat >"$work/after-push.yml" <<'YAML'
jobs:
  ui: {}
  baseline:
    if: github.event_name == 'push'
  sweep:
    needs: baseline
    if: needs.baseline.outputs.full == 'true'
  later:
    needs: sweep
  gate:
    needs: [ui]
YAML
assert_passes 'a job that needs one running only on other events is not required' reach after-push

cat >"$work/always-after-push.yml" <<'YAML'
jobs:
  ui: {}
  baseline:
    if: github.event_name == 'push'
  sweep:
    needs: baseline
    if: always()
  gate:
    needs: [ui]
YAML
assert_exit 'a job that runs whatever its needs did is required' 2 "job 'sweep'" reach always-after-push

cat >"$work/after-gate.yml" <<'YAML'
jobs:
  ui:
    runs-on: ubuntu-latest
  gate:
    needs: [ui]
  publish:
    needs: gate
  report:
    needs: [publish]
YAML
assert_passes 'a job after the gate is not required' reach after-gate

cat >"$work/upstream.yml" <<'YAML'
jobs:
  plan:
    runs-on: ubuntu-latest
  part:
    needs: plan
  merge:
    needs: [plan, part]
    if: ${{ !cancelled() }}
  gate:
    needs: [merge]
YAML
assert_passes 'a job a gate need needs is reached' reach upstream

cat >"$work/opted-out.yml" <<'YAML'
jobs:
  ui: {}
  diagram:
    runs-on: ubuntu-latest
    continue-on-error: true
  gate:
    needs: [ui]
YAML
assert_passes 'a job that continues on error is not required' reach opted-out

cat >"$work/step-opt-out.yml" <<'YAML'
jobs:
  ui: {}
  diagram:
    runs-on: ubuntu-latest
    steps:
      - run: tbls doc
        continue-on-error: true
  gate:
    needs: [ui]
YAML
assert_exit 'a step that continues on error does not opt its job out' 2 "job 'diagram'" reach step-opt-out

echo "the real workflow"

real="$here/../.github/workflows/ci.yml"
all=$(yq -o=json '.jobs.gate.needs | map({"key": ., "value": {"result": "success", "outputs": {}}}) | from_entries' "$real")
assert_passes 'the gate passes ci.yml with every needed job succeeded' "$script" pull_request "$all" "$real"
assert_passes 'and reads ci.yml by default' "$script" push "$all"

finish_tests
