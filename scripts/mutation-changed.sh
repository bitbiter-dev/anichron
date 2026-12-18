#!/usr/bin/env bash
# Usage: scripts/mutation-changed.sh [--base <ref>] [--print | --matrix] [--all] [source-file ...]
#
# Runs Stryker over only the C# files changed since the merge-base with <ref>
# (default origin/master): committed, staged, unstaged and untracked. A changed
# test file <Name><Suffix>Tests.cs in <Project>.Tests.Unit selects, in <Project>,
# the file <Name><Suffix>.cs, else the file declaring that type, else the file
# named after the longest leading CamelCase part of it (ProxySweepEndpointsHttp
# finds ProxySweepEndpoints.cs); stryker-sweep.sh --subject-of names <Project>.
# The tests of a project that is no mutation target (Anichron.Testing) are not
# mutated. Test changes that map to no source file exit 1 unless the source
# files they cover are passed explicitly, as paths relative to src/.
#
# Before Stryker, the unit suite runs once: a failing test fails its project's
# run. A failing suite exits 1 with no Stryker run.
#
# One Stryker run per mutation target project (scripts/mutation-targets.sh),
# through scripts/stryker-sweep.sh, so against that project's own unit test
# project, one after another, each with its own TMPDIR. Every run goes ahead;
# the exit status is the worst of them. Files outside every target project are
# named and skipped. --all runs every target project, whole: the local full
# sweep.
#
# --matrix prints CI's plan instead, as JSON: {"scope", "projects": [{"name",
# "project", "args", "reason"}]}, one entry per Stryker run, its args for
# scripts/stryker-sweep.sh, and "reason" only on a project run whole. A changed
# *Tests.cs that names no single source file adds a run "<Project> (changed
# tests)" with --since:<merge-base>, which tests the mutants its tests cover,
# minus that project's changed sources. A change a scoped run cannot see runs
# whole, in a local run as in the plan:
#   - its own project: a non-C# or deleted C# file in a target project or its
#     unit test project (a lock file, a project file);
#   - every target project: a root build input (Directory.*, .editorconfig,
#     stryker-config.json, the solution), a central package change beyond its
#     versions, a non-C# file in a project that is no mutation target, or a
#     changed dotnet-stryker version in .config/dotnet-tools.json; in the plan
#     also a changed test file not named *Tests.cs that names no source file,
#     and a C# file in a project that is no mutation target (Anichron.Testing,
#     a test double, a test base class), which a local run asks the sources
#     for, or names;
#   - nothing: a version-only central package change (its changed lock files
#     count), the lock file of a project that is no target, a file in no .NET
#     project, or in the tests of a project that is no target.
# The scope is "full" when every target project runs whole, as with --all,
# else "changed", possibly with no projects. The paths in stryker-config.json's
# since.ignore-changes-in, the LFS fixtures among them, are left out of every
# list.
#
# Unit tests and Stryker run under the heavy lock (scripts/with-lock.sh).
# A local pre-check only; the full sweep in CI is the authority. See
# docs/mutation-testing.md, "The scoped local run".
set -euo pipefail

base='origin/master'
print=false
matrix=false
all=false
explicit=()

while [ "$#" -gt 0 ]; do
  case "$1" in
    --base) base="${2:?--base needs a ref}"; shift 2 ;;
    --print) print=true; shift ;;
    --matrix) matrix=true; shift ;;
    --all) all=true; shift ;;
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
    -*) echo "unknown option: $1" >&2; exit 2 ;;
    *) explicit+=("${1#src/}"); shift ;;
  esac
done

# The target projects a scoped run cannot see a change in, by folder, with those changed paths.
declare -A whole=()

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root=$(git rev-parse --show-toplevel)
src="$root/src"
cd "$root"

# Notes go to stderr under --matrix, whose stdout is the plan.
say() {
  if $matrix; then echo "$@" >&2; else echo "$@"; fi
}

# One planned run: the csproj path in $1, its Stryker args on stdin, one per line.
# $2, if given, is appended to the run's name; $3, if given, is why it runs whole.
plan_entry() {
  jq -R -s -c --arg csproj "$(basename "$1")" --arg suffix "${2:-}" --arg reason "${3:-}" \
    '{name: (($csproj | rtrimstr(".csproj")) + $suffix), project: $csproj, args: split("\n")[:-1]}
     + if $reason == "" then {} else {reason: $reason} end'
}

every_target() {
  local projects
  projects=$("$here/mutation-targets.sh" "$src") || exit 2
  [ -n "$projects" ] || { echo 'scripts/mutation-targets.sh listed no projects' >&2; exit 2; }
  printf '%s\n' "$projects"
}

# Every target project, whole, for the reason in $1: planned, printed or run.
full_plan() {
  local projects project every
  echo "running every mutation target project: $1" >&2
  projects=$(every_target) || exit 2
  if $matrix; then
    while IFS= read -r project; do
      printf '%s\n' --project "$(basename "$project")" | plan_entry "$project" '' "$1"
    done <<<"$projects" | jq -s -c '{scope: "full", projects: .}'
    exit 0
  fi
  files=''
  mapfile -t every <<<"$projects"
  if $print; then
    for project in "${every[@]}"; do
      args_for "$project"
    done
    exit 0
  fi
  run_projects "${every[@]}"
}

exclusions=()
while IFS= read -r glob; do
  exclusions+=(-m "$glob")
done < <(jq -r '."stryker-config".mutate[]' "$src/stryker-config.json")

args_for() {
  local project="$1" dir="${1%/*}/" target
  printf '%s\n' --project "$(basename "$project")"
  while IFS= read -r target; do
    printf '%s\n' -m "**/$target"
  done < <(awk -v dir="$dir" 'index($0, dir) == 1' <<<"$files")
  printf '%s\n' "${exclusions[@]+"${exclusions[@]}"}"
}

# A local run's args: the whole project when a scoped run cannot see its change.
local_args_for() {
  if [ -n "${whole[${1%%/*}]:-}" ]; then
    files='' args_for "$1"
  else
    args_for "$1"
  fi
}

since_args_for() {
  local project="$1" dir="${1%/*}/" target
  printf '%s\n' --project "$(basename "$project")" "--since:$merge_base"
  printf '%s\n' "${exclusions[@]+"${exclusions[@]}"}"
  while IFS= read -r target; do
    [ -n "$target" ] && printf '%s\n' -m "!**/$target"
  done < <(awk -v dir="$dir" 'index($0, dir) == 1' <<<"$files")
}

# Runs the unit suite once, then Stryker over each project in "$@" through
# scripts/stryker-sweep.sh, one after another, each with its own TMPDIR.
run_projects() {
  local run_tmp project name arg status worst=0 args
  run_tmp=$(mktemp -d "${TMPDIR:-/tmp}/mutation-changed.XXXXXXXX") \
    || { echo 'could not create a private temp dir' >&2; exit 2; }
  trap 'rm -rf "$run_tmp"' EXIT

  cd "$src"
  echo '== unit tests'
  if ! "$here/with-lock.sh" heavy dotnet test --solution Anichron.slnx; then
    echo "== unit tests failed: fix them before mutating; a failing test fails its project's Stryker run" >&2
    exit 1
  fi

  for project in "$@"; do
    name=$(basename "$project" .csproj)
    args=()
    while IFS= read -r arg; do
      args+=("$arg")
    done < <(local_args_for "$project")
    mkdir "$run_tmp/$name"
    echo "== $name"
    status=0
    TMPDIR="$run_tmp/$name" "$here/with-lock.sh" heavy "$here/stryker-sweep.sh" "${args[@]}" || status=$?
    echo "== $name: exit $status"
    [ "$status" -le "$worst" ] || worst=$status
  done
  exit "$worst"
}

if $all; then
  if ! $matrix && { $print || [ "${#explicit[@]}" -gt 0 ]; }; then
    echo '--all takes neither --print nor source files' >&2
    exit 2
  fi
  full_plan 'asked for with --all'
fi

if ! merge_base=$(git merge-base "$base" HEAD 2>/dev/null); then
  echo "cannot find a merge-base with '$base'; fetch it or pass --base <ref>" >&2
  exit 2
fi

unread=()
while IFS= read -r glob; do
  unread+=(":(exclude,glob)src/$glob")
done < <(jq -r '."stryker-config".since."ignore-changes-in"[]?' "$src/stryker-config.json")

changed=$(
  {
    git diff --name-only --no-renames --diff-filter=d "$merge_base" -- 'src/*.cs' ${unread[@]+"${unread[@]}"}
    git ls-files --others --exclude-standard -- 'src/*.cs' ${unread[@]+"${unread[@]}"}
  } | LC_ALL=C sort -u
)

stryker_version() {
  jq -r '.tools["dotnet-stryker"].version // empty' 2>/dev/null || true
}

targets=()
unmapped=()
since_projects=()
unmapped_support=()
outside_tests=()
known_targets=''

# Whether the project folder $1 under src/ is a mutation target project.
is_target() {
  [ -n "$known_targets" ] || known_targets=$(every_target) || exit 2
  awk -F/ '{ print $1 }' <<<"$known_targets" | grep -xF -- "$1" >/dev/null
}

# The source file in $1 (a project folder under src/) that the test class $2 covers, if exactly one.
subject_of() {
  local project="$1" name="$2" match stem shorter
  match=$(cd "$src" && find "$project" -name "$name.cs" -not -path '*/obj/*' -not -path '*/bin/*')
  if [ -z "$match" ]; then
    match=$(cd "$src" && grep -rlE --include='*.cs' --exclude-dir=obj --exclude-dir=bin \
      "(class|record|struct|interface)[[:space:]]+$name([^[:alnum:]_]|\$)" "$project" || true)
  fi
  stem="$name"
  while [ -z "$match" ]; do
    shorter=$(sed -E 's/[A-Z][a-z0-9]*$//' <<<"$stem")
    [ -n "$shorter" ] && [ "$shorter" != "$stem" ] || break
    stem=$shorter
    match=$(cd "$src" && find "$project" -name "$stem.cs" -not -path '*/obj/*' -not -path '*/bin/*')
  done
  if [ -n "$match" ] && [ "$(wc -l <<<"$match")" -eq 1 ]; then
    printf '%s' "$match"
  fi
}

# Whether the folder $1 under src/ holds a project of the solution.
in_solution() {
  grep -oE '<Project Path="[^"]+"' "$src/Anichron.slnx" | sed -E 's/^<Project Path="([^/]*)\/.*$/\1/' | grep -xF -- "$1" >/dev/null
}

# Whether src/Directory.Packages.props differs from the merge-base's only in its package versions.
versions_only() {
  local file=src/Directory.Packages.props strip='s/(<PackageVersion[^>]*[[:space:]]Version=")[^"]*"/\1"/' was
  was=$(git show "$merge_base:$file" 2>/dev/null) && [ -f "$file" ] \
    && [ "$(sed -E "$strip" <<<"$was")" = "$(sed -E "$strip" "$file")" ]
}

every_reasons=()

{
  roots=()
  beyond=()
  while IFS= read -r path; do
    [ -n "$path" ] || continue
    rel="${path#src/}"
    case "$rel" in
      Directory.Packages.props)
        versions_only || every_reasons+=("a central package change beyond versions: $rel")
        continue ;;
      Directory.*|.editorconfig|stryker-config.json|*.slnx) roots+=("$rel"); continue ;;
      */*) ;;
      *) continue ;;
    esac
    folder="${rel%%/*}"
    project=$("$here/stryker-sweep.sh" --subject-of "$rel")
    if [ -n "$project" ]; then
      ! is_target "$project" || whole[$project]+="${whole[$project]:+ }$rel"
    elif is_target "$folder"; then
      whole[$folder]+="${whole[$folder]:+ }$rel"
    elif [ "${rel#*/}" != packages.lock.json ] && in_solution "$folder"; then
      beyond+=("$rel")
    fi
  done < <(
    {
      git diff --name-only --no-renames "$merge_base" -- src ${unread[@]+"${unread[@]}"}
      git ls-files --others --exclude-standard -- src ${unread[@]+"${unread[@]}"}
    } | LC_ALL=C sort -u | LC_ALL=C comm -23 - <(echo "$changed")
  )
  [ "${#roots[@]}" -eq 0 ] || every_reasons+=("a shared build input changed: ${roots[*]}")
  [ "${#beyond[@]}" -eq 0 ] || every_reasons+=("changed outside every mutation target project: ${beyond[*]}")
  was=$({ git show "$merge_base:.config/dotnet-tools.json" 2>/dev/null || true; } | stryker_version)
  now=$({ cat .config/dotnet-tools.json 2>/dev/null || true; } | stryker_version)
  [ "$was" = "$now" ] || every_reasons+=("the Stryker version changed: ${was:-none} -> ${now:-none}")
}

while IFS= read -r path; do
  [ -n "$path" ] || continue
  rel="${path#src/}"
  project=$("$here/stryker-sweep.sh" --subject-of "$rel")
  case "$project" in
    ?*)
      file=$(basename "$rel")
      name="${file%Tests.cs}"
      match=''
      if ! is_target "$project"; then
        outside_tests+=("$rel")
        continue
      fi
      if [ "$name" != "$file" ]; then
        match=$(subject_of "$project" "$name")
      fi
      if [ -n "$match" ]; then
        targets+=("$match")
      else
        unmapped+=("$rel")
        if [ "$name" != "$file" ]; then
          since_projects+=("$project")
        else
          unmapped_support+=("$rel")
        fi
      fi
      ;;
    *) targets+=("$rel") ;;
  esac
done <<<"$changed"

for file in "${explicit[@]+"${explicit[@]}"}"; do
  if [ ! -f "$src/$file" ]; then
    echo "explicit source file not found under src/: $file" >&2
    exit 2
  fi
  targets+=("$file")
done

if [ "${#unmapped_support[@]}" -gt 0 ] && $matrix; then
  every_reasons+=("changed test files that name no single source file: ${unmapped_support[*]}")
fi

if [ "${#unmapped[@]}" -gt 0 ] && ! $matrix; then
  echo 'changed test files that name no single source file:' >&2
  printf '  %s\n' "${unmapped[@]}" >&2
  if [ "${#explicit[@]}" -eq 0 ]; then
    echo 'pass the source files they cover, relative to src/, e.g.' >&2
    echo '  scripts/mutation-changed.sh Anichron.API/Endpoints/AdminUserEndpoints.cs' >&2
    exit 1
  fi
fi

if [ "${#outside_tests[@]}" -gt 0 ]; then
  say "not mutated (tests of no mutation target project): ${outside_tests[*]}"
fi

empty_plan() {
  say "$1"
  if $matrix; then echo '{"scope":"changed","projects":[]}'; fi
  exit 0
}

if [ "${#targets[@]}" -eq 0 ] && [ "${#since_projects[@]}" -eq 0 ] \
  && [ "${#every_reasons[@]}" -eq 0 ] && [ "${#whole[@]}" -eq 0 ]; then
  empty_plan "nothing changed under src/ since $base; nothing to mutate"
fi

[ -n "$known_targets" ] || known_targets=$("$here/mutation-targets.sh" "$src") || exit 2
projects="$known_targets"
files=$(printf '%s\n' "${targets[@]+"${targets[@]}"}" | sort -u)

outside="$files"
runs=()
while IFS= read -r project; do
  [ -n "$project" ] || continue
  dir="${project%/*}/"
  if [ -z "$(awk -v dir="$dir" 'index($0, dir) == 1' <<<"$files")" ]; then
    [ -n "${whole[${project%%/*}]:-}" ] || continue
  fi
  outside=$(awk -v dir="$dir" 'index($0, dir) != 1' <<<"$outside")
  runs+=("$project")
done <<<"$projects"

since_runs=()
if $matrix && [ "${#since_projects[@]}" -gt 0 ]; then
  wanted=$(printf '%s\n' "${since_projects[@]}" | sort -u)
  while IFS= read -r project; do
    [ -n "$project" ] || continue
    grep -qxF -- "${project%%/*}" <<<"$wanted" && since_runs+=("$project")
  done <<<"$projects"
fi

if [ -n "$outside" ]; then
  outside=$(tr '\n' ' ' <<<"$outside" | sed 's/ $//')
  if $matrix; then
    every_reasons+=("changed outside every mutation target project: $outside")
  else
    echo "not mutated (in no mutation target project): $outside"
  fi
fi

if [ "${#every_reasons[@]}" -gt 0 ]; then
  reason=$(printf '%s; ' "${every_reasons[@]}")
  full_plan "${reason%; }"
fi

if [ "${#runs[@]}" -eq 0 ] && [ "${#since_runs[@]}" -eq 0 ] && [ "${#whole[@]}" -eq 0 ]; then
  empty_plan 'no changed file is in a mutation target project; nothing to mutate'
fi

if ! $matrix; then
  for project in "${runs[@]}"; do
    [ -z "${whole[${project%%/*}]:-}" ] || say "running ${project%%/*} whole: changed beyond what a scoped run sees: ${whole[${project%%/*}]}"
  done
fi

if $print; then
  for project in "${runs[@]}"; do
    local_args_for "$project"
  done
  exit 0
fi

if $matrix; then
  {
    while IFS= read -r project; do
      folder="${project%%/*}"
      if [ -n "${whole[$folder]:-}" ]; then
        reason="changed beyond what a scoped run sees: ${whole[$folder]}"
        echo "running $folder whole: $reason" >&2
        printf '%s\n' --project "$(basename "$project")" | plan_entry "$project" '' "$reason"
      elif [ -n "$(awk -v dir="$folder/" 'index($0, dir) == 1' <<<"$files")" ]; then
        args_for "$project" | plan_entry "$project"
      fi
    done <<<"$projects"
    for project in "${since_runs[@]+"${since_runs[@]}"}"; do
      [ -n "${whole[${project%%/*}]:-}" ] || since_args_for "$project" | plan_entry "$project" ' (changed tests)'
    done
  } | jq -s -c --argjson all "$(grep -c . <<<"$projects")" \
    '{scope: (if length == $all and all(.[]; has("reason")) then "full" else "changed" end), projects: .}'
  exit 0
fi

run_projects "${runs[@]}"
