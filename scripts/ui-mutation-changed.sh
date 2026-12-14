#!/usr/bin/env bash
# Usage: scripts/ui-mutation-changed.sh [--base <ref>] [--pr <number>] [--all] [--print | --setup | --fingerprint | --artifacts]
#        scripts/ui-mutation-changed.sh [--base <ref>] [--pr <number>] --plan <file>
#        scripts/ui-mutation-changed.sh --all --plan <file>
#        scripts/ui-mutation-changed.sh --shard <n> <plan>
#
# Runs StrykerJS over the UI's whole mutation scope (src/Anichron.UI) in
# incremental mode: a mutant whose code and covering tests are unchanged since
# the baseline (reports/stryker-incremental.json) keeps its recorded result.
# The commit the baseline was measured on sits next to it
# (reports/stryker-incremental.commit), with the fingerprint of the measurement
# setup its results hold (reports/stryker-incremental.setup).
#   - No UI file changed since the merge-base with <ref> (default
#     origin/master; committed, staged, unstaged, untracked, deleted): nothing
#     to mutate, exit 0.
#   - A local baseline whose commit is unknown is discarded. Without a local
#     baseline, one is seeded from master (scripts/ui-mutation-seed.sh);
#     without one, every mutant runs. --pr seeds from that pull request's own
#     run first (ui-mutation-seed.sh --pr), and a run that writes no baseline
#     then leaves none in reports/, so CI uploads only what this run measured.
#   - Otherwise an incremental run, also when the measurement setup (the
#     `setup` list below, printed by --setup) changed since the baseline's
#     commit: it says so, and the master push re-measures every mutant
#     (scripts/ui-mutation-promote.sh).
# --all runs every mutant regardless (--force) and writes a fresh baseline.
# A run that writes the baseline records HEAD and its setup; the seed's commit
# and setup when the setup changed since the seed; nothing when the setup
# differs from HEAD. Stryker runs under the heavy lock (scripts/with-lock.sh),
# after clearing sandboxes an aborted run left behind (its static-leaks
# reporter exits mid-run).
#   --print        prints the Stryker arguments instead of running it.
#   --setup        prints the measurement setup's files.
#   --fingerprint  prints HEAD's setup fingerprint.
#   --artifacts    prints the artifact names, as name=value lines for
#                  $GITHUB_OUTPUT: incremental (master's baseline), pr (a
#                  passing PR run's file, by HEAD's tree) and, with --pr, run
#                  (that PR's runs). Workflows and scripts take them from here.
#
# A pull request's run and a full sweep in CI are split over jobs, joined by
# ui-mutation-merge.sh:
#   --plan seeds as above, then writes <file> instead of running: `shards`
#     (none, one or two, a matrix's include), the config's `mutate` list, and
#     `split`, the whole files shard 2 takes. It estimates each file of the
#     baseline still in scope: the mutants on the lines its diff with the
#     baseline's source touches; those covered by a test of a test file
#     changed since the baseline's commit (the merge-base when unknown); and
#     its static ones when any such test file changed.
#     Over `split_above` re-tests, those files go, largest first, to the
#     lighter shard.
#   --all --plan estimates every mutant of the baseline, seeded from master
#     under any setup, records `full` in the plan and leaves no seed behind.
#   --shard runs shard <n> of <plan> on the baseline as it is, its commit
#     unknown or not; a `full` plan's shard drops any baseline and runs every
#     mutant (--force). Shard 2 runs on exactly `split`, shard 1 on the mutate
#     list without those files, a single shard on the list. It refuses a `split`
#     entry that is not an existing file the list takes (ui-mutation-scope.mjs)
#     and any entry with a comma. A run that writes no baseline leaves none
#     and exits with Stryker's status; one that writes it exits 0, since the
#     merged report is the gate.
#
# See docs/mutation-testing.md, "The UI".
set -euo pipefail

base='origin/master'
all=false
print=false
setup_only=false
fingerprint_only=false
artifacts_only=false
pr=''
plan=''
shard=''
split_above=200

absolute() { case "$1" in /*) echo "$1" ;; *) echo "$PWD/$1" ;; esac; }

while [ "$#" -gt 0 ]; do
  case "$1" in
    --base) base="${2:?--base needs a ref}"; shift 2 ;;
    --pr) pr="${2:?--pr needs a number}"; shift 2 ;;
    --all) all=true; shift ;;
    --print) print=true; shift ;;
    --setup) setup_only=true; shift ;;
    --fingerprint) fingerprint_only=true; shift ;;
    --artifacts) artifacts_only=true; shift ;;
    --plan) plan=$(absolute "${2:?--plan needs a file}"); shift 2 ;;
    --shard)
      shard="${2:?--shard needs a shard and a plan}"
      plan=$(absolute "${3:?--shard needs a plan}"); shift 3 ;;
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done

if [ -n "$plan" ] && { $print || { $all && { [ -n "$shard" ] || [ -n "$pr" ]; }; }; }; then
  echo '--plan takes no --print, --all --plan no --pr, --shard neither --all nor --print' >&2
  exit 2
fi

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root=$(git rev-parse --show-toplevel)
ui="$root/src/Anichron.UI"
baseline="$ui/reports/stryker-incremental.json"
commit_file="$ui/reports/stryker-incremental.commit"
setup_file="$ui/reports/stryker-incremental.setup"
setup=(src/Anichron.UI/stryker.config.json src/Anichron.UI/vite.config.ts src/Anichron.UI/package.json src/Anichron.UI/pnpm-lock.yaml)
cd "$root"

fingerprint() { git ls-tree "$1" -- "${setup[@]}" | git hash-object --stdin; }

refuse() { echo "$1" >&2; exit 1; }

# The UI files under <path>... changed since <ref>, relative to the UI.
changed_since() {
  local ref="$1"
  shift
  {
    git diff --name-only "$ref" -- "$@"
    git ls-files --others --exclude-standard -- "$@"
  } | sed 's#^src/Anichron.UI/##' | sort -u
}

# Prints each argument the config's mutate list leaves out.
out_of_scope() {
  [ "$#" -gt 0 ] || return 0
  (cd "$ui" && pnpm exec node "$here/ui-mutation-scope.mjs" "$@")
}

json_lines() { jq -R . | jq -sc 'map(select(. != ""))'; }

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

# Each tracked UI source file in scope with its line count, as SPLIT's input.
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
# estimated from the baseline against <ref>. With --all every mutant counts,
# or each file's lines without a baseline, and the plan is `full`.
write_plan() {
  local mutate outside scoped lines since candidates=() scope=() full='{}'
  mutate=$(jq -c '.mutate' "$ui/stryker.config.json")
  ! $all || full='{"full": true}'
  mkdir -p "$(dirname "$plan")"
  if $all && [ ! -f "$baseline" ]; then
    by_lines | jq --argjson mutate "$mutate" --argjson above "$split_above" --argjson full "$full" \
      "$SPLIT + \$full" >"$plan"
    return 0
  fi
  if [ "$1" -eq 0 ] || [ ! -f "$baseline" ]; then
    jq -n --argjson n "$1" --argjson mutate "$mutate" --argjson full "$full" \
      '{shards: [range(1; $n + 1) | {shard: .}], mutate: $mutate, split: [], estimate: null} + $full' >"$plan"
    return 0
  fi
  while IFS= read -r file; do
    [ ! -f "$ui/$file" ] || candidates+=("$file")
  done < <(jq -r '.files | keys[]' "$baseline")
  outside=$(out_of_scope "${candidates[@]+"${candidates[@]}"}")
  scoped=$(printf '%s\n' "${candidates[@]+"${candidates[@]}"}" | grep -vxF -f <(printf '%s\n' "$outside") || true)
  mapfile -t scope < <(sed '/^$/d' <<<"$scoped")
  if $all; then
    since=$(printf '%s\n' "${candidates[@]+"${candidates[@]}"}" | json_lines)
    lines=$(jq -n '$ARGS.positional | map({key: ., value: [[0, infinite]]}) | from_entries' --args "${scope[@]+"${scope[@]}"}")
  else
    since=$(changed_since "$2" src/Anichron.UI | json_lines)
    lines=$(changed_lines "${scope[@]+"${scope[@]}"}" \
      | jq -Rn '[inputs | split("\t") | {path: .[0], range: (if .[1] == "*" then [0, infinite] else .[1:] | map(tonumber) end)}]
          | group_by(.path) | map({key: .[0].path, value: map(.range)}) | from_entries')
  fi
  jq --argjson mutate "$mutate" --argjson above "$split_above" --argjson since "$since" \
    --argjson full "$full" --argjson candidates "$(json_lines <<<"$scoped")" \
    --argjson lines "$lines" "$ESTIMATE | $SPLIT + \$full" "$baseline" >"$plan"
}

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

if $setup_only; then
  printf '%s\n' "${setup[@]}"
  exit 0
fi
if $fingerprint_only; then
  fingerprint HEAD
  exit 0
fi
if $artifacts_only; then
  echo 'incremental=ui-mutation-incremental'
  echo "pr=ui-mutation-pr-$(git rev-parse 'HEAD^{tree}')"
  [ -z "$pr" ] || echo "run=ui-mutation-run-$pr"
  exit 0
fi

args=()
drift=''
commit=''
if [ -n "$shard" ]; then
  shard_args
  commit=$(cat "$commit_file" 2>/dev/null || true)
  if [ -n "$commit" ] && ! git cat-file -e "$commit^{commit}" 2>/dev/null; then
    commit=''
  fi
elif $all && [ -n "$plan" ]; then
  [ -f "$baseline" ] || "$here/ui-mutation-seed.sh" >/dev/null || true
  write_plan 1
  rm -f "$ui"/reports/stryker-incremental.*
  jq -r '"planned \(.shards | length) shard\(if (.shards | length) > 1 then "s" else "" end) of a full run: \(.estimate.total // "unestimated,") re-tests"
    + (if .split == [] then "" else "; shard 2 takes \(.split | join(" "))" end)' "$plan"
  exit 0
elif $all; then
  args=(--force)
else
  if ! merge_base=$(git merge-base "$base" HEAD 2>/dev/null); then
    echo "cannot find a merge-base with '$base'; fetch it or pass --base <ref>" >&2
    exit 2
  fi

  changed=$(changed_since "$merge_base" src/Anichron.UI)

  if [ -z "$changed" ]; then
    echo "nothing changed under src/Anichron.UI since $base; nothing to mutate"
    [ -z "$plan" ] || write_plan 0
    exit 0
  fi

  if [ -f "$baseline" ]; then
    commit=$(cat "$commit_file" 2>/dev/null || true)
    if [ -z "$commit" ] || ! git cat-file -e "$commit^{commit}" 2>/dev/null; then
      echo "discarding the local baseline; the commit it was measured on is unknown"
      rm -f "$ui"/reports/stryker-incremental.*
      commit=''
    fi
  fi

  if [ ! -f "$baseline" ]; then
    seeded=$("$here/ui-mutation-seed.sh" ${pr:+--pr "$pr"}) || seeded=''
    if [ -n "$pr" ]; then
      read -r source commit <<<"$seeded"
    else
      source=master commit=$seeded
    fi
    if [ -z "$seeded" ]; then
      commit=''
      echo "no incremental baseline from master; every mutant runs"
    elif [ "$source" = pr ] && [ -z "$commit" ]; then
      echo "seeded the incremental baseline from the PR's run, measured under this setup on a commit this checkout lacks"
    elif [ "$source" = pr ]; then
      echo "seeded the incremental baseline from the PR's run at $commit"
    elif [ "$source" = setup ]; then
      echo "the PR's run was measured under another setup; seeded the incremental baseline from master's artifact at $commit"
    elif [ "$source" = weekly ]; then
      echo "the PR's run predates the weekly full run; seeded the incremental baseline from master's artifact at $commit"
    elif [ "$source" = unchecked ]; then
      echo "the PR's run cannot be checked or fetched; seeded the incremental baseline from master's artifact at $commit"
    else
      echo "seeded the incremental baseline from master's artifact at $commit"
    fi
  fi
fi

if [ -n "$commit" ]; then
  drift=$(changed_since "$commit" "${setup[@]}")
  if [ -n "$drift" ]; then
    echo "the measurement setup changed since the baseline's commit: $(tr '\n' ' ' <<<"$drift" | sed 's/ $//'); incremental here, the master push re-measures every mutant"
  fi
fi

if [ -n "$plan" ] && [ -z "$shard" ]; then
  write_plan 1 "${commit:-$merge_base}"
  jq -r '"planned \(.shards | length) shard\(if (.shards | length) > 1 then "s" else "" end): \(.estimate.total // "every mutant,") estimated re-tests"
    + (if .split == [] then "" else "; shard 2 takes \(.split | join(" "))" end)' "$plan"
  exit 0
fi

if $print; then
  [ "${#args[@]}" -eq 0 ] || printf '%s\n' "${args[@]}"
  exit 0
fi

stamp=$(mktemp "${TMPDIR:-/tmp}/ui-mutation-stamp.XXXXXXXX")
trap 'rm -f "$stamp"' EXIT
touch -t 197001010001 "$stamp"
[ ! -f "$baseline" ] || touch -t 197001010000 "$baseline"

status=0
(
  cd "$ui"
  "$here/with-lock.sh" heavy sh -c 'rm -rf "$1" && shift && exec "$@"' sh \
    "$(jq -r '.tempDirName // ".stryker-tmp"' stryker.config.json)" \
    pnpm exec stryker run "${args[@]+"${args[@]}"}"
) || status=$?

if [ "$baseline" -nt "$stamp" ]; then
  if [ -n "$(git status --porcelain -- "${setup[@]}")" ]; then
    rm -f "$commit_file" "$setup_file"
  elif [ -n "$drift" ]; then
    echo "$commit" >"$commit_file"
    fingerprint "$commit" >"$setup_file"
  else
    git rev-parse HEAD >"$commit_file"
    fingerprint HEAD >"$setup_file"
  fi
elif [ -n "$pr" ] || [ -n "$shard" ]; then
  rm -f "$ui"/reports/stryker-incremental.*
fi
if [ -n "$shard" ] && [ -f "$baseline" ] && [ "$status" -ne 0 ]; then
  echo "Stryker exited $status; the merge of the shards decides the gate"
  status=0
fi
exit "$status"
