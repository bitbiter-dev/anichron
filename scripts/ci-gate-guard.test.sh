#!/usr/bin/env bash
# Tests for ci-gate-guard.sh. Run: scripts/ci-gate-guard.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/ci-gate-guard.sh"

# guard_passes <label> <workflow>; guard_fails <label> <needle> <workflow>
guard_passes() { assert_exit "$1" 0 '' "$script" "$2"; }
guard_fails() { assert_exit "$1" 1 "$2" "$script" "$3"; }

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# workflow <name>: stdin is the YAML; prints the file's path.
workflow() {
  cat >"$work/$1.yml"
  printf '%s' "$work/$1.yml"
}

wired=$(workflow wired <<'EOF'
on:
  pull_request:

jobs:
  changes:
    name: Changes
    runs-on: ubuntu-latest
    outputs:
      backend: ${{ steps.areas.outputs.backend }}
    steps:
      - id: areas
        run: echo backend=true >>"$GITHUB_OUTPUT"

  checks:
    name: Checks
    needs: changes
    if: needs.changes.outputs.backend == 'true'
    runs-on: ubuntu-latest
    steps:
      - run: dotnet test

  mutation:
    name: Mutation
    needs: [changes, checks]
    if: >-
      ${{ !cancelled()
      && needs.changes.outputs.backend == 'true' }}
    runs-on: ubuntu-latest
    steps:
      - if: needs.changes.outputs.backend == 'true'
        run: echo a step-level condition does not count

  ui:
    name: UI
    runs-on: ubuntu-latest
    steps:
      - run: pnpm test

  gate:
    name: CI gate
    needs:
      - changes
      - checks
      - mutation
      - ui
    if: always()
    runs-on: ubuntu-latest
    steps:
      - run: >-
          scripts/ci-gate.sh "$EVENT" "$NEEDS"
          --backend checks --backend mutation
EOF
)

echo "wired"

guard_passes 'the gate names exactly the jobs that skip with the backend' "$wired"

echo "drift"

guard_fails 'a backend job the gate does not name is reported' 'mutation' "$(workflow unnamed <<'EOF'
jobs:
  changes:
    runs-on: ubuntu-latest
  checks:
    needs: changes
    if: needs.changes.outputs.backend == 'true'
  mutation:
    needs: [changes]
    if: needs.changes.outputs.backend == 'true'
  gate:
    needs: [changes, checks, mutation]
    steps:
      - run: scripts/ci-gate.sh "$EVENT" "$NEEDS" --backend checks
EOF
)"

guard_fails 'a job the gate names but that never skips with the backend is reported' 'ui' "$(workflow overnamed <<'EOF'
jobs:
  changes:
    runs-on: ubuntu-latest
  ui:
    runs-on: ubuntu-latest
  gate:
    needs: [changes, ui]
    steps:
      - run: scripts/ci-gate.sh "$EVENT" "$NEEDS" --backend ui
EOF
)"

guard_fails 'a backend job without changes in its needs is reported' 'integration' "$(workflow no-changes-need <<'EOF'
jobs:
  changes:
    runs-on: ubuntu-latest
  integration:
    needs: checks
    if: needs.changes.outputs.backend == 'true'
  gate:
    needs: [changes, integration]
    steps:
      - run: scripts/ci-gate.sh "$EVENT" "$NEEDS" --backend integration
EOF
)"

guard_passes 'a backend job outside the gate needs no gate entry' "$(workflow outside-gate <<'EOF'
jobs:
  changes:
    runs-on: ubuntu-latest
  mutation-targets:
    needs: changes
    if: needs.changes.outputs.backend == 'true'
  mutation:
    needs: [changes, mutation-targets]
    if: ${{ !cancelled() }}
  gate:
    needs: [changes, mutation]
    steps:
      - run: scripts/ci-gate.sh "$EVENT" "$NEEDS"
EOF
)"

guard_fails 'a step-level backend condition does not make a backend job' 'checks' "$(workflow step-level <<'EOF'
jobs:
  changes:
    runs-on: ubuntu-latest
  checks:
    needs: changes
    steps:
      - if: needs.changes.outputs.backend == 'true'
        run: dotnet test
  gate:
    needs: [changes, checks]
    steps:
      - run: scripts/ci-gate.sh "$EVENT" "$NEEDS" --backend checks
EOF
)"

guard_fails 'a job that needs only a lookalike of changes is reported' 'integration' "$(workflow lookalike-need <<'EOF'
jobs:
  changes:
    runs-on: ubuntu-latest
  integration:
    needs: detect-changes
    if: needs.changes.outputs.backend == 'true'
  gate:
    needs: [changes, integration]
    steps:
      - run: scripts/ci-gate.sh "$EVENT" "$NEEDS" --backend integration
EOF
)"

guard_fails 'a condition that runs a job when the backend is unchanged does not make a backend job' 'checks' "$(workflow inverted <<'EOF'
jobs:
  changes:
    runs-on: ubuntu-latest
  checks:
    needs: changes
    if: needs.changes.outputs.backend != 'true'
  gate:
    needs: [changes, checks]
    steps:
      - run: scripts/ci-gate.sh "$EVENT" "$NEEDS" --backend checks
EOF
)"

echo "required jobs"

guard_fails 'a pull request job outside the gate is reported' "'docs' runs on pull requests" "$(workflow missing-need <<'EOF'
jobs:
  changes:
    runs-on: ubuntu-latest
  docs:
    needs: changes
    if: needs.changes.outputs.tested != 'true'
  gate:
    needs: [changes]
EOF
)"

guard_passes 'a job outside the gate that runs only on other events is not required' "$(workflow other-events <<'EOF'
jobs:
  baseline:
    if: github.event_name == 'push' && github.ref == 'refs/heads/master'
  weekly:
    if: >-
      ${{ !cancelled()
      && github.event_name == 'schedule' }}
  pruned:
    if: github.event_name != 'pull_request'
  gate:
    needs: []
EOF
)"

guard_fails 'a job that may also run on a pull request is required' "'built'" "$(workflow also-pr <<'EOF'
jobs:
  built:
    if: >-
      ${{ github.event_name == 'pull_request'
      || github.event_name == 'workflow_dispatch' }}
  gate:
    needs: []
EOF
)"

guard_fails 'an or beside another event is required' "'either'" "$(workflow either <<'EOF'
jobs:
  either:
    if: github.event_name == 'push' || needs.changes.outputs.tested != 'true'
  gate:
    needs: []
EOF
)"

guard_fails 'a step-level event condition does not exclude a job' "'stepped'" "$(workflow step-event <<'EOF'
jobs:
  stepped:
    runs-on: ubuntu-latest
    steps:
      - if: github.event_name == 'push'
        run: echo only the step
  gate:
    needs: []
EOF
)"

guard_passes 'a job that needs one running only on other events is not required' "$(workflow after-push <<'EOF'
jobs:
  baseline:
    if: github.event_name == 'push'
  sweep:
    needs: baseline
    if: needs.baseline.outputs.full == 'true'
  later:
    needs: sweep
  gate:
    needs: []
EOF
)"

guard_fails 'a job that runs whatever its needs did is required' "'sweep'" "$(workflow always-after-push <<'EOF'
jobs:
  baseline:
    if: github.event_name == 'push'
  sweep:
    needs: baseline
    if: always()
  gate:
    needs: []
EOF
)"

guard_passes 'a job after the gate is not required' "$(workflow after-gate <<'EOF'
jobs:
  ui:
    runs-on: ubuntu-latest
  gate:
    needs: [ui]
  publish:
    needs: gate
  report:
    needs: [publish]
EOF
)"

guard_passes 'a job a gate need needs is reached' "$(workflow upstream <<'EOF'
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
EOF
)"

guard_passes 'a job that continues on error is not required' "$(workflow opted-out <<'EOF'
jobs:
  diagram:
    runs-on: ubuntu-latest
    continue-on-error: true
  gate:
    needs: []
EOF
)"

guard_fails 'a step that continues on error does not opt its job out' "'diagram'" "$(workflow step-opt-out <<'EOF'
jobs:
  diagram:
    runs-on: ubuntu-latest
    steps:
      - run: tbls doc
        continue-on-error: true
  gate:
    needs: []
EOF
)"

echo "misconfiguration"

out=$("$script" "$work/missing.yml" 2>&1); status=$?
if [ "$status" -eq 2 ]; then pass 'a missing workflow is refused'; else fail 'a missing workflow is refused' 'exit 2' "exit $status with: $out"; fi

no_gate=$(workflow no-gate <<'EOF'
jobs:
  checks:
    runs-on: ubuntu-latest
EOF
)
out=$("$script" "$no_gate" 2>&1); status=$?
if [ "$status" -eq 2 ] && [[ "$out" == *gate* ]]; then pass 'a workflow without a gate job is refused'; else fail 'a workflow without a gate job is refused' 'exit 2 naming the gate' "exit $status with: $out"; fi

finish_tests
