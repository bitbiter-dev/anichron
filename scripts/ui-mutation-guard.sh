#!/usr/bin/env bash
# Usage: scripts/ui-mutation-guard.sh [repo-root]
#
# The UI's counterpart of mutation-guard.sh. Fails when the StrykerJS setup in
# src/Anichron.UI drifts from the rules in CLAUDE.md ("The UI") and ADR 0014:
#   - stryker.config.json keeps testRunner "vitest", thresholds of 100,
#     incremental mode on, no ignoreStatic, and its static-leaks reporter;
#   - its mutate list starts from "src/**/*.ts", and every other entry (an
#     exclusion, or a view file brought back into scope) is named in ADR 0014;
#   - no workflow, hook, script or package.json script passes a flag that
#     changes what is measured (--mutate, --incremental, --ignoreStatic, ...),
#     except --mutate in ui-mutation-changed.sh's shard_args, whose --shard
#     narrows a split run to whole files and checks them at run time;
#   - --force appears only in ui-mutation-changed.sh;
#   - a flag counts as passed to StrykerJS on every line but a comment of a
#     unit (stryker-callers.sh) that runs it: `stryker run`, the
#     @stryker-mutator/core package, a `pnpm ... mutate`, or a "stryker" or
#     "mutate" argument in JSON; elsewhere, on each line naming stryker.
#     ui-mutation-changed.sh is read whole, in every mode, whatever it names;
#   - workflows run StrykerJS only through scripts/ui-mutation-changed.sh,
#     the weekly full run calls ui-mutation-split.yml with no pr, a full
#     sweep, which it plans with --all;
#   - no workflow or script but ui-mutation-changed.sh spells a UI mutation
#     artifact's name; the rest take it from --artifacts;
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
[ "$runner" = vitest ] || violations+=("stryker.config.json: testRunner is \"$runner\", must be \"vitest\"")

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

changed_script=scripts/ui-mutation-changed.sh

js_lines=$("$here/stryker-callers.sh" \
  'stryker[[:space:]]+run|@stryker-mutator/core|stryker\.js|pnpm([[:space:]]+[^[:space:]]+)*[[:space:]]+mutate([[:space:]]|$)|"(stryker|mutate)"' "$root")

stryker_lines() {
  if [ "$1" = "$changed_script" ]; then
    grep -Ev '^[[:space:]]*(#|$)' "$root/$1"
  else
    awk -F'\t' -v file="$1" '$1 == file { print substr($0, length(file) + 2) }' <<<"$js_lines"
  fi
}

flag_pattern() { echo "(^|[[:space:](\"'=,])($1)([[:space:]=),\"']|\$)"; }

flag_in() {
  local pattern file
  pattern=$(flag_pattern "$1")
  for file in $({ cut -f1 <<<"$js_lines"; [ ! -f "$root/$changed_script" ] || echo "$changed_script"; } | sort -u); do
    stryker_lines "$file" | grep -E -- "$pattern" >/dev/null && echo "$file"
  done
  return 0
}

measuring='incremental|incrementalFile|ignoreStatic|ignorePatterns|testFiles|testRunner|coverageAnalysis|allowEmpty|inPlace|files'
while IFS= read -r file; do
  [ -n "$file" ] && violations+=("$file: passes a StrykerJS flag that changes what is measured; settings live in stryker.config.json")
done < <(
  flag_in "--($measuring)"
  flag_in '--mutate|-m' | grep -vxF "$changed_script" || true
  [ ! -f "$root/$changed_script" ] \
    || ! stryker_lines "$changed_script" | sed '/^shard_args() {$/,/^}$/d' | grep -E -- "$(flag_pattern '--mutate|-m')" >/dev/null \
    || echo "$changed_script"
)

while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != "$changed_script" ] \
    && violations+=("$file: passes --force to StrykerJS, sanctioned only in ui-mutation-changed.sh")
done < <(flag_in '--force')

while IFS= read -r file; do
  [ -n "$file" ] && violations+=("$file: runs StrykerJS directly; workflows go through scripts/ui-mutation-changed.sh")
done < <(cd "$root" && grep -lE '(stryker[[:space:]]+run|pnpm([[:space:]]+run)?[[:space:]]+mutate)' .github/workflows/*.yml .github/workflows/*.yaml 2>/dev/null || true)

weekly=.github/workflows/mutation-divergence.yml
split=.github/workflows/ui-mutation-split.yml
if [ -f "$root/$weekly" ]; then
  grep -qF "uses: ./$split" "$root/$weekly" \
    || violations+=("$weekly: the weekly full run must call $(basename "$split")")
  ! grep -qE '^[[:space:]]+pr:' "$root/$weekly" \
    || violations+=("$weekly: the weekly full run must pass no pr to $(basename "$split")")
fi
[ ! -f "$root/$split" ] || grep -q 'ui-mutation-changed\.sh --all --plan' "$root/$split" \
  || violations+=("$split: must plan a full sweep with ui-mutation-changed.sh --all")

while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != "$changed_script" ] \
    && violations+=("$file: spells a UI mutation artifact's name; take it from ui-mutation-changed.sh --artifacts")
done < <(cd "$root" && grep -lE 'ui-mutation-(incremental|pr-|run-)' .github/workflows/*.yml scripts/*.sh 2>/dev/null \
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
