#!/usr/bin/env bash
# Usage: scripts/mutation-guard.sh [repo-root]
#
# Fails when the mutation-testing setup drifts from the rules in CLAUDE.md
# ("Mutation testing") and docs/mutation-testing.md:
#   - stryker-config.json keeps test-runner "mtp", thresholds of 100 and any
#     since section disabled ("enabled": false);
#   - no workflow or script passes --with-baseline or a threshold flag, and
#     --concurrency appears only in mutation-divergence.yml;
#   - --since and --mutate/-m come only from mutation-changed.sh's plan
#     (Anichron.Tools.Mutation; --since for a run of changed tests), except
#     the spans of the errored mutants stryker-sweep.sh retests, which come
#     from Anichron.Tools.Stryker.ReportRetest; --project comes only from that
#     plan, which CI's jobs take it from, and from stryker-sweep.sh, which
#     requires it. These count on every line but a comment of a unit
#     (stryker-callers.sh) that runs Stryker: `dotnet stryker`,
#     stryker-sweep.sh, or a "stryker" argument in JSON; elsewhere, on each
#     line naming stryker. The other checks read every caller whole;
#   - workflows and scripts run Stryker only through scripts/stryker-sweep.sh,
#     the only place that passes --test-project (ADR 0010);
#   - ADR 0005 names a type declared in every file with a `// Stryker disable`
#     directive, and every path excluded in stryker-config.json's mutate list;
#   - every project that opts out of IsMutationTarget has a `!**/<Name>/**`
#     entry in that list, and every such whole-project entry names a project
#     that opts out (scripts/mutation-targets.sh);
#   - no project that ships is mutated weekly only (IsMutatedWeeklyOnly, ADR
#     0028): one with a Dockerfile, or one such a project references, directly
#     or not;
#   - no workflow, script or C# of src/Anichron.Tools but its
#     Stryker/ProjectReports.cs spells a project report's artifact name
#     (mutation-part-); the rest take it from the plan's `artifact` or
#     `scripts/tools.sh mutation-report artifacts`.
#
# Exit 0: all hold. Exit 1: violations, one per line on stdout. Exit 2: the
# config, the ADR or the solution's projects cannot be read.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="${1:-$(cd "$here/.." && pwd)}"
config="$root/src/stryker-config.json"
adr=$(ls "$root"/docs/adr/0005-*.md 2>/dev/null | head -n 1 || true)

if [ ! -r "$config" ] || [ -z "$adr" ]; then
  echo "cannot read src/stryker-config.json or docs/adr/0005-*.md under $root" >&2
  exit 2
fi

if ! kinds=$("$here/mutation-targets.sh" "$root/src"); then
  echo "cannot list the mutation target projects under $root/src" >&2
  exit 2
fi
weekly=$(sed -n 's/^weekly //p' <<<"$kinds")
targets=$(sed -nE 's/^(target|weekly) //p' <<<"$kinds")
opted_out=$(sed -n 's/^opted-out //p' <<<"$kinds")

violations=()

runner=$(jq -r '."stryker-config"."test-runner" // "unset"' "$config")
[ "$runner" = mtp ] || violations+=("stryker-config.json: test-runner is \"$runner\", must be \"mtp\" (ADR 0001)")

since=$(jq -r '."stryker-config" | if has("since") then .since.enabled | tostring else "false" end' "$config")
[ "$since" = false ] || violations+=("stryker-config.json: since.enabled is $since, must be false; only a run for changed tests passes --since")

for key in break low high; do
  value=$(jq -r --arg key "$key" '."stryker-config".thresholds[$key] // "unset"' "$config")
  [ "$value" = 100 ] || violations+=("stryker-config.json: thresholds.$key is $value, must be 100")
done

callers=()
while IFS= read -r file; do
  callers+=("$file")
done < <("$here/stryker-callers.sh" --list "$root")

flag_in() {
  local pattern="$1" file
  for file in "${callers[@]+"${callers[@]}"}"; do
    grep -Eq -- "$pattern" "$root/$file" && echo "$file"
  done
  return 0
}

net_lines=$("$here/stryker-callers.sh" \
  'stryker-sweep\.sh|dotnet[[:space:]]+(tool[[:space:]]+run[[:space:]]+)?(dotnet-)?stryker|dotnet-stryker|"stryker"' "$root")

net_flag_in() {
  local pattern file text
  pattern="(^|[[:space:]\"'(=])($1)([[:space:]=:\"')]|\$)"
  while IFS=$'\t' read -r file text; do
    [[ "$text" =~ $pattern ]] && echo "$file"
  done <<<"$net_lines" | sort -u
}

while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != scripts/mutation-changed.sh ] \
    && violations+=("$file: passes --since, sanctioned only in mutation-changed.sh: it tests 0 mutants in a worktree")
done < <(net_flag_in '--since')

while IFS= read -r file; do
  [ -n "$file" ] && violations+=("$file: passes --with-baseline, which tests 0 mutants in a worktree")
done < <(flag_in '(^|[[:space:]"])--with-baseline([[:space:]=:]|$)')

while IFS= read -r file; do
  [ -n "$file" ] && violations+=("$file: passes a threshold flag; the gate is stryker-config.json's thresholds")
done < <(flag_in '(^|[[:space:]])--(break-at|threshold-low|threshold-high)([[:space:]=:]|$)')

while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != .github/workflows/mutation-divergence.yml ] \
    && violations+=("$file: passes --concurrency, sanctioned only in mutation-divergence.yml")
done < <(flag_in '(^|[[:space:]])--concurrency([[:space:]=:]|$)')

while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != scripts/mutation-changed.sh ] \
    && violations+=("$file: passes --mutate, sanctioned only in mutation-changed.sh")
done < <(net_flag_in '--mutate|-m')

while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != scripts/mutation-changed.sh ] && [ "$file" != scripts/stryker-sweep.sh ] \
    && violations+=("$file: passes --project, sanctioned only in mutation-changed.sh and stryker-sweep.sh")
done < <(net_flag_in '--project')

while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != scripts/stryker-sweep.sh ] \
    && violations+=("$file: runs dotnet stryker directly; every run goes through scripts/stryker-sweep.sh")
done < <(flag_in 'dotnet[[:space:]]+stryker')

while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != scripts/stryker-sweep.sh ] \
    && violations+=("$file: passes --test-project, sanctioned only in stryker-sweep.sh: a project runs against its own unit test project")
done < <(flag_in '(^|[[:space:]"])(--test-project|-tp)([[:space:]=]|$)')

adr_text=$(cat "$adr")

while IFS= read -r path; do
  [ -n "$path" ] || continue
  [[ "$adr_text" == *"$path"* ]] || violations+=("stryker-config.json excludes $path, which ADR 0005 does not name")
done < <(jq -r '."stryker-config".mutate[]? | select(startswith("!")) | sub("^!(\\*\\*/)?"; "")' "$config")

whole_projects=$(jq -r '."stryker-config".mutate[]? | (capture("^!\\*\\*/(?<name>[^/*]+)/\\*\\*$")? | .name)' "$config")

while IFS= read -r project; do
  [ -n "$project" ] || continue
  grep -qxF -- "${project%%/*}" <<<"$whole_projects" \
    || violations+=("$project opts out of IsMutationTarget, but stryker-config.json's mutate has no \"!**/${project%%/*}/**\", so the full sweep mutates it")
done <<<"$opted_out"

while IFS= read -r project; do
  [ -n "$project" ] || continue
  grep -qxF -- "${project%%/*}" <<<"$whole_projects" \
    && violations+=("stryker-config.json excludes all of ${project%%/*}, a mutation target; set IsMutationTarget to false in $project instead")
done <<<"$targets"

shipped=()
pending=()
for dockerfile in "$root"/src/*/Dockerfile; do
  [ ! -e "$dockerfile" ] || pending+=("$(basename "$(dirname "$dockerfile")")")
done
while [ "${#pending[@]}" -gt 0 ]; do
  folder="${pending[0]}"
  pending=("${pending[@]:1}")
  [[ " ${shipped[*]} " != *" $folder "* ]] || continue
  shipped+=("$folder")
  while IFS= read -r reference; do
    pending+=("$reference")
  done < <(grep -ohE '<ProjectReference[^>]*Include="[^"]+"' "$root/src/$folder"/*.csproj 2>/dev/null \
    | sed -E 's/.*Include="([^"]*[\\/])?([^\\/"]+)\.csproj"$/\2/')
done

while IFS= read -r project; do
  [ -n "$project" ] || continue
  if [ "${#shipped[@]}" -eq 0 ]; then
    violations+=("$project is mutated weekly only, but no src/*/Dockerfile tells which projects ship")
  elif [[ " ${shipped[*]} " == *" ${project%%/*} "* ]]; then
    violations+=("$project ships, so every change to it is mutated; remove its IsMutatedWeeklyOnly")
  fi
done <<<"$weekly"

while IFS= read -r file; do
  [ -n "$file" ] || continue
  named=false
  while IFS= read -r type; do
    [[ "$adr_text" == *"$type"* ]] && { named=true; break; }
  done < <(grep -oE '(class|record|struct|interface)[[:space:]]+[A-Z][A-Za-z0-9]*' "$root/$file" | awk '{print $2}')
  $named || violations+=("$file: has a Stryker directive, but ADR 0005 names none of its types")
done < <(cd "$root" && grep -rl --include='*.cs' 'Stryker disable' src 2>/dev/null | grep -v '\.Tests\.Unit/' | sort)

names=src/Anichron.Tools/Stryker/ProjectReports.cs
while IFS= read -r file; do
  [ -n "$file" ] && [ "$file" != "$names" ] \
    && violations+=("$file: spells a project report's artifact name; take it from scripts/tools.sh mutation-report artifacts or the plan's artifact")
done < <(cd "$root" && {
  grep -rlF 'mutation-part-' .github/workflows scripts
  grep -rlF --include='*.cs' 'mutation-part-' src/Anichron.Tools
} 2>/dev/null \
  | grep -v '\.test\.sh$' | grep -vxF "scripts/$(basename "${BASH_SOURCE[0]}")" | sort || true)

if [ "${#violations[@]}" -gt 0 ]; then
  printf '%s\n' "${violations[@]}"
  exit 1
fi
echo "mutation setup matches its rules"
