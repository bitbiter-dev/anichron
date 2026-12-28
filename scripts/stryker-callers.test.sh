#!/usr/bin/env bash
# Tests for stryker-callers.sh. Run: scripts/stryker-callers.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/stryker-callers.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/stryker-callers-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

tree() {
  rm -rf "$work/repo"
  mkdir -p "$work/repo/.github/workflows" "$work/repo/scripts/fixtures" "$work/repo/.husky" "$work/repo/src/Anichron.UI"
}

check() { assert_output "$1" 0 "$2" "$script" 'tool run' "$work/repo"; }

tab=$'\t'

echo 'stryker-callers.sh'

tree
printf '#!/usr/bin/env bash\n# calls tool run\nargs=(--flag)\n\ntool run "${args[@]}"\n' >"$work/repo/scripts/a.sh"
check 'a script naming the tool prints every line but a comment or a blank' \
  "scripts/a.sh${tab}args=(--flag)
scripts/a.sh${tab}tool run \"\${args[@]}\""

tree
printf '#!/usr/bin/env bash\n# tool run\nargs=(--flag)\n' >"$work/repo/scripts/a.sh"
check 'a script naming the tool only in a comment prints nothing' ''

tree
printf '{ "calls": ["tool run"] }\n' >"$work/repo/scripts/verification.json"
check 'the table of the calls agents may not make is no caller' ''

tree
printf 'other --flag\n' >"$work/repo/scripts/a.sh"
check 'a script not naming the tool prints nothing' ''

tree
printf 'other --flag\nother stryker --flag\n# stryker\n' >"$work/repo/scripts/a.sh"
check 'a caller not naming the tool still prints each line naming stryker' "scripts/a.sh${tab}other stryker --flag"

tree
cat >"$work/repo/.github/workflows/ci.yml" <<'YAML'
jobs:
  build:
    runs-on: ubuntu-latest
    steps:
      - name: Other
        run: other --flag
      # tool run in a comment
      - name: Run
        env:
          ARGS: x
        with:
          paths:
            - a
        run: |
          args=(--flag)
          # a comment
          - not a step
          tool run "${args[@]}"
      - run: after --flag
  next:
    needs: [build]
    steps:
      - run: tool run
YAML
check 'a workflow prints only the steps naming the tool, a nested list and a block scalar whole' \
  ".github/workflows/ci.yml${tab}name: Run
.github/workflows/ci.yml${tab}env:
.github/workflows/ci.yml${tab}  ARGS: x
.github/workflows/ci.yml${tab}with:
.github/workflows/ci.yml${tab}  paths:
.github/workflows/ci.yml${tab}    - a
.github/workflows/ci.yml${tab}run: |
.github/workflows/ci.yml${tab}  args=(--flag)
.github/workflows/ci.yml${tab}  - not a step
.github/workflows/ci.yml${tab}  tool run \"\${args[@]}\"
.github/workflows/ci.yml${tab}run: tool run"

tree
cat >"$work/repo/.github/workflows/ci.yml" <<'YAML'
jobs:
  build:
    steps: [{name: Other, run: other --flag}, {run: "tool run --flag", env: {A: b}}] # tool run --force
  call:
    uses: ./.github/workflows/other.yml
    with: {args: tool run --x}
  quiet:
    steps:
      - run: other # tool run --force
YAML
check 'flow style reads as block style, and a trailing comment is no line' \
  ".github/workflows/ci.yml${tab}run: tool run --flag
.github/workflows/ci.yml${tab}env:
.github/workflows/ci.yml${tab}  A: b
.github/workflows/ci.yml${tab}uses: ./.github/workflows/other.yml
.github/workflows/ci.yml${tab}with:
.github/workflows/ci.yml${tab}  args: tool run --x"

tree
printf 'on: push\nenv: {ARGS: tool run --y}\njobs:\n  a:\n    steps:\n      - run: other\n' >"$work/repo/.github/workflows/ci.yml"
check 'what lies outside the jobs is a unit too' \
  ".github/workflows/ci.yml${tab}\"on\": push
.github/workflows/ci.yml${tab}env:
.github/workflows/ci.yml${tab}  ARGS: tool run --y"

tree
printf 'jobs: [unclosed\n' >"$work/repo/.github/workflows/ci.yml"
out=$("$script" 'tool run' "$work/repo" 2>&1); status=$?
if [ "$status" -ne 0 ]; then pass 'a workflow yq cannot read fails'; else fail 'a workflow yq cannot read fails' 'a non-zero exit' "exit 0 with: $out"; fi

tree
printf '{ "scripts": { "mutate": "tool run" } }\n' >"$work/repo/src/Anichron.UI/package.json"
printf '{ "tasks": [ { "args": ["tool run"] } ] }\n' >"$work/repo/.husky/task-runner.json"
check 'the UI package.json and the hook config are callers' \
  ".husky/task-runner.json${tab}{ \"tasks\": [ { \"args\": [\"tool run\"] } ] }
src/Anichron.UI/package.json${tab}{ \"scripts\": { \"mutate\": \"tool run\" } }"

tree
for file in mutation-guard.sh ui-mutation-guard.sh stryker-callers.sh a.test.sh fixtures/a.sh; do
  printf 'tool run --flag\n' >"$work/repo/scripts/$file"
done
check 'the guards, this script, the tests and the fixtures are not callers' ''

tree
printf 'other\n' >"$work/repo/scripts/a.sh"
printf 'jobs:\n' >"$work/repo/.github/workflows/ci.yml"
printf '{}\n' >"$work/repo/src/Anichron.UI/package.json"
printf 'tool run\n' >"$work/repo/scripts/mutation-guard.sh"
out=$("$script" --list "$work/repo" 2>&1)
want=$'.github/workflows/ci.yml\nscripts/a.sh\nsrc/Anichron.UI/package.json'
if [ "$out" = "$want" ]; then pass '--list prints every caller, naming the tool or not'; else fail '--list prints every caller, naming the tool or not' "$want" "$out"; fi

tree
out=$("$script" 2>&1); status=$?
if [ "$status" -eq 2 ]; then pass 'no pattern is a usage error'; else fail 'no pattern is a usage error' 'exit 2' "exit $status with: $out"; fi

finish_tests
