#!/usr/bin/env bash
# Usage: scripts/ui-mutation-guard.sh [repo-root]
#
# The UI's counterpart of mutation-guard.sh. Fails when the StrykerJS setup in
# src/Anichron.UI drifts from the rules in CLAUDE.md ("The UI") and ADR 0014:
#   - stryker.config.json keeps testRunner "vitest-killer-first", thresholds
#     of 100, incremental mode on, no ignoreStatic, and its static-leaks
#     reporter;
#   - that runner is stryker/killer-first.ts, loaded with its killerFirst.hints
#     file and wrapping the "vitest" runner of @stryker-mutator/vitest-runner,
#     which stays loaded;
#   - its vitest.configFile is stryker/vitest.config.ts, which runs mutants on
#     the kept worker (pool: keptThreads()) with the bail runner
#     (stryker/bail-runner.ts);
#   - its mutate list starts from "src/**/*.ts", and every other entry (an
#     exclusion, or a view file brought back into scope) is named in ADR 0014;
#   - no workflow, hook, script, package.json script or runner passes a flag
#     that changes what is measured (--mutate, --incremental, --ignoreStatic,
#     ...), except --mutate in the tool's StrykerArguments.cs, which narrows a
#     split run's shard to whole files the tool checks at run time, and the
#     re-run of a run's wall-clock timeouts to their spans;
#   - --force appears only in StrykerArguments.cs (--all, a full plan's
#     shard, the re-run);
#   - a flag counts as passed to StrykerJS on every line but a comment of a
#     unit (stryker-callers.sh) that runs it: `stryker run`, the
#     @stryker-mutator/core package, a `pnpm ... mutate`, or a "stryker" or
#     "mutate" argument in JSON; elsewhere, on each line naming stryker.
#     The runners, the C# of src/Anichron.Tools/UiMutation and each script
#     calling it through `tools.sh ui-mutation`, are read whole, whatever
#     they name;
#   - workflows run StrykerJS only through `scripts/tools.sh ui-mutation`;
#   - ui-mutation-split.yml plans with `scripts/tools.sh ui-mutation plan`
#     --pr "$PR", so the mode is its caller's `pr`. Among its callers'
#     `with:`, a `pr` is only the pull request's number, a caller passing it
#     does not `publish`, the weekly full run passes none, and only ci.yml's
#     caller without a `pr` passes `keep-red`;
#   - no workflow, script or C# of the tool but its ArtifactNames.cs spells a
#     UI mutation artifact's name (incremental, red, pr, run, plan or shard; a file
#     such as ui-mutation-plan.json is no artifact); the rest take it from
#     `scripts/tools.sh ui-mutation artifacts`;
#   - every UI file with a `// Stryker disable` directive is named in ADR 0014.
#
# Exit 0: all hold. Exit 1: violations, one per line on stdout. Exit 2: the
# config or the ADR cannot be read.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="${1:-$(cd "$here/.." && pwd)}"
ui="src/Anichron.UI"
config="$root/$ui/stryker.config.json"
adr=$(ls "$root"/docs/adr/0014-*.md 2>/dev/null | head -n 1 || true)
self="scripts/$(basename "${BASH_SOURCE[0]}")"

if [ ! -r "$config" ] || [ -z "$adr" ] || ! jq -e . "$config" >/dev/null 2>&1; then
  echo "cannot read $ui/stryker.config.json or docs/adr/0014-*.md under $root" >&2
  exit 2
fi

violations=()

runner=$(jq -r '.testRunner // "unset"' "$config")
[ "$runner" = vitest-killer-first ] || violations+=("stryker.config.json: testRunner is \"$runner\", must be \"vitest-killer-first\"")

wrapper="$root/$ui/stryker/killer-first.ts"
jq -e '(.plugins // []) | index("@stryker-mutator/vitest-runner") and index("./stryker/killer-first.ts")' "$config" >/dev/null \
  && jq -e '.killerFirst.hints | type == "string"' "$config" >/dev/null \
  && grep -qF "from '@stryker-mutator/vitest-runner'" "$wrapper" 2>/dev/null \
  && grep -qF "plugin.name === 'vitest'" "$wrapper" \
  || violations+=("stryker.config.json: the killer-first runner is not loaded over the vitest runner with its hints; mutants then run without their recorded killer first")

vitest_config="$root/$ui/stryker/vitest.config.ts"
[ "$(jq -r '.vitest.configFile // "unset"' "$config")" = stryker/vitest.config.ts ] \
  && grep -qF 'pool: keptThreads()' "$vitest_config" 2>/dev/null \
  && grep -qF "runner: './stryker/bail-runner.ts'" "$vitest_config" \
  || violations+=("stryker.config.json: vitest.configFile is not stryker/vitest.config.ts with the kept-threads pool and the bail runner; mutants then each start a new worker")

for key in break low high; do
  value=$(jq -r --arg key "$key" '.thresholds[$key] // "unset"' "$config")
  [ "$value" = 100 ] || violations+=("stryker.config.json: thresholds.$key is $value, must be 100")
done

[ "$(jq -r '.incremental // false' "$config")" = true ] \
  || violations+=("stryker.config.json: incremental is off; pull requests then run every mutant")

[ "$(jq -r '.ignoreStatic // false' "$config")" = false ] \
  || violations+=("stryker.config.json: ignoreStatic is set; it hides mutants from the gate")

jq -e '(.plugins // []) | index("./stryker/static-leaks.ts")' "$config" >/dev/null \
  && jq -e '(.reporters // []) | index("static-leaks")' "$config" >/dev/null \
  || violations+=("stryker.config.json: the static-leaks reporter is not loaded; a leak then reruns the whole suite per mutant")

[ "$(jq -r '.mutate[0] // "unset"' "$config")" = 'src/**/*.ts' ] \
  || violations+=('stryker.config.json: mutate must start with "src/**/*.ts", the logic files')

adr_text=$(cat "$adr")

while IFS= read -r entry; do
  [ -n "$entry" ] || continue
  [[ "$adr_text" == *"${entry#!}"* ]] || violations+=("stryker.config.json: mutate entry $entry is not named in ADR 0014")
done < <(jq -r '.mutate[1:][]?' "$config")

tool=src/Anichron.Tools/UiMutation
arguments_file="$tool/StrykerArguments.cs"
names_file="$tool/ArtifactNames.cs"
runners=()
while IFS= read -r file; do
  runners+=("$file")
done < <(cd "$root" && {
  find "$tool" -name '*.cs' 2>/dev/null
  grep -lE 'tools\.sh"?[[:space:]]+ui-mutation' scripts/*.sh 2>/dev/null | grep -v '\.test\.sh$' | grep -vxF "$self"
} | sort)
is_runner() { printf '%s\n' "${runners[@]}" | grep -xF "$1" >/dev/null; }

js_lines=$("$here/stryker-callers.sh" \
  'stryker[[:space:]]+run|@stryker-mutator/core|stryker\.js|pnpm([[:space:]]+[^[:space:]]+)*[[:space:]]+mutate([[:space:]]|$)|"(stryker|mutate)"' "$root")

stryker_lines() {
  if is_runner "$1"; then
    grep -Ev '^[[:space:]]*(#|//|$)' "$root/$1"
  else
    awk -F'\t' -v file="$1" '$1 == file { print substr($0, length(file) + 2) }' <<<"$js_lines"
  fi
}

flag_pattern() { echo "(^|[[:space:](\"'=,])($1)([[:space:]=),\"']|\$)"; }

flag_in() {
  local pattern file
  pattern=$(flag_pattern "$1")
  for file in $({ cut -f1 <<<"$js_lines"; for runner in "${runners[@]}"; do [ ! -f "$root/$runner" ] || echo "$runner"; done; } | sort -u); do
    stryker_lines "$file" | grep -E -- "$pattern" >/dev/null && echo "$file"
  done
  return 0
}

measuring='incremental|incrementalFile|ignoreStatic|ignorePatterns|testFiles|testRunner|coverageAnalysis|allowEmpty|inPlace|files'
while IFS= read -r file; do
  [ -n "$file" ] && violations+=("$file: passes a StrykerJS flag that changes what is measured; settings live in stryker.config.json")
done < <(
  flag_in "--($measuring)"
  flag_in '--mutate|-m' | grep -vxF "$arguments_file" || true
)

while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != "$arguments_file" ] \
    && violations+=("$file: passes --force to StrykerJS, sanctioned only in $arguments_file")
done < <(flag_in '--force')

while IFS= read -r file; do
  [ -n "$file" ] && violations+=("$file: runs StrykerJS directly; workflows go through scripts/tools.sh ui-mutation")
done < <(cd "$root" && grep -lE '(stryker[[:space:]]+run|pnpm([[:space:]]+run)?[[:space:]]+mutate)' .github/workflows/*.yml .github/workflows/*.yaml 2>/dev/null || true)

weekly=.github/workflows/mutation-divergence.yml
split=.github/workflows/ui-mutation-split.yml
[ ! -f "$root/$weekly" ] || grep -qF "uses: ./$split" "$root/$weekly" \
  || violations+=("$weekly: the weekly full run must call $(basename "$split")")
[ ! -f "$root/$split" ] || grep -qF 'scripts/tools.sh ui-mutation plan --base "origin/$BASE" --pr "$PR"' "$root/$split" \
  || violations+=("$split: must plan with scripts/tools.sh ui-mutation plan --pr \"\$PR\", its caller's pr")

# Each `with:` input of a job calling the split, as <file> <TAB> <uses line> <TAB> <key> <TAB> <value>.
split_inputs() {
  local file
  cd "$root"
  for file in .github/workflows/*.yml .github/workflows/*.yaml; do
    [ -f "$file" ] || continue
    yq '.jobs[]? | select(.uses == "./'"$split"'") | (.uses | line) as $line
      | .with // {} | to_entries[] | [filename, $line, .key, .value] | @tsv' "$file" || return 1
  done
}
inputs=$(split_inputs)
passes_pr() {
  awk -F'\t' -v f="$1" -v j="$2" '$1 == f && $2 == j && $3 == "pr" { found = 1 } END { exit !found }' <<<"$inputs"
}
pr_number='${{ github.event.pull_request.number }}'
while IFS=$'\t' read -r file job key value; do
  [ -n "$file" ] || continue
  if [ "$key" = pr ] && [ "$value" != "$pr_number" ]; then
    violations+=("$file:$job: passes $(basename "$split") a pr other than the pull request's number")
  fi
  if [ "$key" = pr ] && [ "$file" = "$weekly" ]; then
    violations+=("$weekly: the weekly full run must pass no pr to $(basename "$split")")
  fi
  if [ "$key" = publish ] && passes_pr "$file" "$job"; then
    violations+=("$file:$job: publishes a pull request's run as master's baseline")
  fi
  if [ "$key" = keep-red ] && { [ "$file" != .github/workflows/ci.yml ] || passes_pr "$file" "$job"; }; then
    violations+=("$file:$job: keeps a red baseline; only a master push's sweep in ci.yml may")
  fi
done <<<"$inputs"

while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != "$names_file" ] \
    && violations+=("$file: spells a UI mutation artifact's name; take it from scripts/tools.sh ui-mutation artifacts")
done < <(cd "$root" && grep -lE 'ui-mutation-(incremental|red|pr-|run-|shard-|plan([^.]|$))' .github/workflows/*.yml scripts/*.sh "$tool"/*.cs 2>/dev/null \
  | grep -v '\.test\.sh$' | grep -vxF "$self" || true)

while IFS= read -r file; do
  [ -n "$file" ] || continue
  [[ "$adr_text" == *"${file#"$ui/"}"* ]] || violations+=("$file: has a Stryker directive, but ADR 0014 does not name it")
done < <(cd "$root" && grep -rl --include='*.ts' --include='*.tsx' --exclude-dir=node_modules \
  'Stryker disable' "$ui/src" 2>/dev/null | sort)

if [ "${#violations[@]}" -gt 0 ]; then
  printf '%s\n' "${violations[@]}"
  exit 1
fi
echo "UI mutation setup matches its rules"
