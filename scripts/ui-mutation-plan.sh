#!/usr/bin/env bash
# Usage: scripts/ui-mutation-plan.sh [--base <ref>] [--pr <number>] <plan>
#
# Plans a UI mutation run split over CI jobs (.github/workflows/
# ui-mutation-split.yml): writes <plan> for ui-mutation-shard.sh and
# ui-mutation-merge.sh, and runs nothing. The plan holds `shards` (none, one
# or two, a matrix's include), the config's `mutate` list, `split`, the whole
# files shard 2 takes, and `estimate`.
#   --pr 0         a full sweep, as the weekly and master runs pass it: every
#                  mutant of master's baseline under any setup, seeded only
#                  for the estimate and left behind for no shard, the plan
#                  marked `full`. Without a baseline it splits every file in
#                  scope over two shards by lines.
#   --pr <number>  that pull request's run: seeds as ui-mutation-changed.sh
#                  does, from its own run first (ui-mutation-seed.sh --pr),
#                  and leaves the seed in reports/ for the shards.
#   no --pr        the same from master's seed.
# A run that is not full estimates each file of the baseline still in scope:
# the mutants on the lines its diff with the baseline's source touches; those
# covered by a test of a test file changed since the baseline's commit (the
# merge-base with <ref>, default origin/master, when unknown); and its static
# ones when any such test file changed. No UI file changed since that
# merge-base: no shard. Over `split_above` re-tests, the files go, largest
# first, to the lighter of two shards.
#
# See docs/mutation-testing.md, "The UI".
set -euo pipefail

base='origin/master'
pr=''
plan=''
split_above=200

absolute() { case "$1" in /*) echo "$1" ;; *) echo "$PWD/$1" ;; esac; }

while [ "$#" -gt 0 ]; do
  case "$1" in
    --base) base="${2:?--base needs a ref}"; shift 2 ;;
    --pr) pr="${2:?--pr needs a number}"; shift 2 ;;
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
    -*) echo "unknown argument: $1" >&2; exit 2 ;;
    *) [ -z "$plan" ] || { echo "one plan only: $1" >&2; exit 2; }; plan=$(absolute "$1"); shift ;;
  esac
done
[ -n "$plan" ] || { echo 'usage: scripts/ui-mutation-plan.sh [--base <ref>] [--pr <number>] <plan>' >&2; exit 2; }
[[ -z "$pr" || "$pr" =~ ^[0-9]+$ ]] || { echo "--pr takes a number: $pr" >&2; exit 2; }

full=false
if [ "$pr" = 0 ]; then
  full=true
  pr=''
fi

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=scripts/ui-mutation-lib.sh
source "$here/ui-mutation-lib.sh"

# Prints <path> <from> <to> (tab-separated, <path> relative to the UI) for
# each range of lines in the baseline's source of <path>... that the working
# tree changes, by whole lines where Stryker's differ works by characters: an
# insertion touches the line it lands on, a deletion also the line it ends on.
# A file the baseline holds no source for prints <path> * *, changed
# throughout.
changed_lines() (
  set -e
  scratch=$(mktemp -d "${TMPDIR:-/tmp}/ui-mutation-plan.XXXXXXXX")
  trap 'rm -rf "$scratch"' EXIT
  jq --raw-output0 '.files as $files | $ARGS.positional[]
    | ., ($files[.].source | if type == "string" then "source", . else "none", "" end)' \
    "$baseline" --args "$@" >"$scratch/sources"
  while IFS= read -r -d '' path && IFS= read -r -d '' kind && IFS= read -r -d '' source; do
    if [ "$kind" = none ]; then
      printf '%s\t*\t*\n' "$path"
      continue
    fi
    printf '%s' "$source" >"$scratch/source"
    ! cmp -s "$scratch/source" "$ui/$path" || continue
    status=0
    git diff --no-index --no-color --no-ext-diff -U0 --ignore-cr-at-eol \
      "$scratch/source" "$ui/$path" >"$scratch/diff" || status=$?
    [ "$status" -le 1 ] || refuse "cannot diff $path against the baseline's source"
    awk -v path="$path" '/^@@ / {
      n = split(substr($2, 2), old, ","); a = old[1] + 0; b = n > 1 ? old[2] + 0 : 1
      n = split($3, new, ","); d = n > 1 ? new[2] + 0 : 1
      if (b == 0) { from = a + 1; to = a + 1 } else if (d == 0) { from = a; to = a + b } else { from = a; to = a + b - 1 }
      printf "%s\t%d\t%d\n", path, from, to
    }' "$scratch/diff"
  done <"$scratch/sources"
)

# Over the baseline: each candidate file's estimated re-tests.
readonly ESTIMATE='
  (reduce $since[] as $path ({}; .[$path] = true)) as $changed
  | (reduce (.testFiles // {} | to_entries[] | select($changed[.key]) | .value.tests // [] | .[].id) as $id
      ({}; .[$id] = true)) as $touched
  | ($touched | length > 0) as $any_test
  | .files as $files
  | [$candidates[] | . as $path | ($lines[$path] // []) as $ranges | $files[$path].mutants as $mutants
      | {path: $path, estimate: ([$mutants[] | . as $mutant | select((.static and $any_test)
          or any((.coveredBy // []) + (.killedBy // []) | .[]; $touched[.])
          or any($ranges[]; ($mutant.location.start.line // 0) <= .[1] and ($mutant.location.end.line // infinite) >= .[0]))]
        | length)}
      | select(.estimate > 0)]
'

# Over each file'''s {path, estimate}: the plan, split when the total passes $above.
readonly SPLIT='
  (map(.estimate) | add // 0) as $total
  | (sort_by(-.estimate, .path)
     | reduce .[] as $file ({one: 0, two: 0, split: []};
         if .two < .one then .two += $file.estimate | .split += [$file.path] else .one += $file.estimate end)) as $balanced
  | if $total > $above and ($balanced.split | length) > 0 then
      {shards: [{shard: 1}, {shard: 2}], mutate: $mutate, split: ($balanced.split | sort),
       estimate: {total: $total, shards: [$balanced.one, $balanced.two]}}
    else
      {shards: [{shard: 1}], mutate: $mutate, split: [], estimate: {total: $total, shards: [$total]}}
    end
'

# Each tracked UI source file in scope with its line count, as SPLIT's input
# for a full plan with no baseline: always split, balanced by lines.
by_lines() {
  local files=() outside
  mapfile -t files < <(git ls-files -- src/Anichron.UI/src | sed 's#^src/Anichron.UI/##')
  outside=$(out_of_scope "${files[@]+"${files[@]}"}")
  printf '%s\n' "${files[@]+"${files[@]}"}" | grep -vxF -f <(printf '%s\n' "$outside") \
    | while IFS= read -r file; do
        jq -nc --arg path "$file" --argjson lines "$(wc -l <"$ui/$file")" '{path: $path, estimate: $lines}'
      done | jq -sc 'map(select(.estimate > 0))'
}

# Writes the plan: <shards> 0 means nothing to mutate; otherwise the split is
# estimated from the baseline against <ref>. A full plan counts every mutant,
# or splits by lines without a baseline, and is marked `full`.
write_plan() {
  local mutate outside scoped lines since candidates=() scope=() marker='{}'
  mutate=$(jq -c '.mutate' "$ui/stryker.config.json")
  ! $full || marker='{"full": true}'
  mkdir -p "$(dirname "$plan")"
  if $full && [ ! -f "$baseline" ]; then
    by_lines | jq --argjson mutate "$mutate" --argjson above -1 --argjson marker "$marker" \
      "$SPLIT + \$marker | .estimate = null" >"$plan"
    return 0
  fi
  if [ "$1" -eq 0 ] || [ ! -f "$baseline" ]; then
    jq -n --argjson n "$1" --argjson mutate "$mutate" --argjson marker "$marker" \
      '{shards: [range(1; $n + 1) | {shard: .}], mutate: $mutate, split: [], estimate: null} + $marker' >"$plan"
    return 0
  fi
  while IFS= read -r file; do
    [ ! -f "$ui/$file" ] || candidates+=("$file")
  done < <(jq -r '.files | keys[]' "$baseline")
  outside=$(out_of_scope "${candidates[@]+"${candidates[@]}"}")
  scoped=$(printf '%s\n' "${candidates[@]+"${candidates[@]}"}" | grep -vxF -f <(printf '%s\n' "$outside") || true)
  mapfile -t scope < <(sed '/^$/d' <<<"$scoped")
  if $full; then
    since=$(printf '%s\n' "${candidates[@]+"${candidates[@]}"}" | json_lines)
    lines=$(jq -n '$ARGS.positional | map({key: ., value: [[0, infinite]]}) | from_entries' --args "${scope[@]+"${scope[@]}"}")
  else
    since=$(changed_since "$2" src/Anichron.UI | json_lines)
    lines=$(changed_lines "${scope[@]+"${scope[@]}"}" \
      | jq -Rn '[inputs | split("\t") | {path: .[0], range: (if .[1] == "*" then [0, infinite] else .[1:] | map(tonumber) end)}]
          | group_by(.path) | map({key: .[0].path, value: map(.range)}) | from_entries')
  fi
  jq --argjson mutate "$mutate" --argjson above "$split_above" --argjson since "$since" \
    --argjson marker "$marker" --argjson candidates "$(json_lines <<<"$scoped")" \
    --argjson lines "$lines" "$ESTIMATE | $SPLIT + \$marker" "$baseline" >"$plan"
}

if $full; then
  [ -f "$baseline" ] || "$here/ui-mutation-seed.sh" >/dev/null || true
  write_plan 1
  rm -f "$ui"/reports/stryker-incremental.*
  jq -r '"planned \(.shards | length) shard\(if (.shards | length) > 1 then "s" else "" end) of a full run: \(.estimate.total // "unestimated,") re-tests"
    + (if .split == [] then "" else "; shard 2 takes \(.split | join(" "))" end)' "$plan"
  exit 0
fi

find_merge_base
if [ -z "$(changed_since "$merge_base" src/Anichron.UI)" ]; then
  echo "nothing changed under src/Anichron.UI since $base; nothing to mutate"
  write_plan 0
  exit 0
fi

seed_baseline
note_drift
write_plan 1 "${commit:-$merge_base}"
jq -r '"planned \(.shards | length) shard\(if (.shards | length) > 1 then "s" else "" end): \(.estimate.total // "every mutant,") estimated re-tests"
  + (if .split == [] then "" else "; shard 2 takes \(.split | join(" "))" end)' "$plan"
