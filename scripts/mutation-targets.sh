#!/usr/bin/env bash
# Usage: scripts/mutation-targets.sh [src-dir]
#
# Lists the non-test projects of <src-dir>/Anichron.slnx (default: src/), sorted,
# one `<kind> <csproj path relative to src-dir>` per line, as one MSBuild process
# evaluates them:
#   target     Stryker mutates it for every change (IsMutationTarget, which
#              Directory.Build.props sets for every non-test project);
#   weekly     a target that also sets IsMutatedWeeklyOnly: only the weekly full
#              run and a sweep someone asks for mutate it (ADR 0028);
#   opted-out  IsMutationTarget is not true.
#
# Exit 0: listed (possibly nothing). Exit 2: the solution cannot be read or a
# project cannot be evaluated.
set -euo pipefail

src=''
while [ "$#" -gt 0 ]; do
  case "$1" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
    -*) echo "unknown option: $1" >&2; exit 2 ;;
    *) src="$1"; shift ;;
  esac
done
src="${src:-$(dirname "${BASH_SOURCE[0]}")/../src}"
[ ! -d "$src" ] || src=$(cd "$src" && pwd)
solution="$src/Anichron.slnx"

if [ ! -r "$solution" ]; then
  echo "cannot read $solution" >&2
  exit 2
fi

export DOTNET_CLI_USE_MSBUILD_SERVER=0
traversal=$(mktemp -d "${TMPDIR:-/tmp}/mutation-targets.XXXXXXXX")
trap 'rm -rf "$traversal"' EXIT

# The traversal is also imported into each project, where its MutationKind target reads the properties.
{
  echo '<Project>'
  echo '  <ItemGroup>'
  grep -oE '<Project Path="[^"]+"' "$solution" | sed -E 's/^<Project Path="(.*)"$/\1/' |
    while IFS= read -r project; do
      printf '    <SolutionProject Include="%s/%s" />\n' "$src" "$project"
    done
  cat <<'XML'
  </ItemGroup>
  <Target Name="MutationKinds" Returns="@(MutationKinds)">
    <MSBuild Projects="@(SolutionProject)" Targets="MutationKind" Properties="CustomAfterMicrosoftCommonTargets=$(MSBuildThisFileFullPath)">
      <Output TaskParameter="TargetOutputs" ItemName="MutationKinds" />
    </MSBuild>
  </Target>
  <Target Name="MutationKind" Returns="@(MutationKind)">
    <ItemGroup>
      <MutationKind Include="$(MSBuildProjectFullPath)" IsMutationTarget="$(IsMutationTarget)" IsMutatedWeeklyOnly="$(IsMutatedWeeklyOnly)" IsTestCodeProject="$(IsTestCodeProject)" />
    </ItemGroup>
  </Target>
</Project>
XML
} >"$traversal/kinds.proj"

if ! result=$(dotnet msbuild "$traversal/kinds.proj" -t:MutationKinds -getTargetResult:MutationKinds -nologo 2>"$traversal/errors") \
  || ! kinds=$(jq -r --arg src "$src/" '.TargetResults.MutationKinds.Items[]
      | (.Identity | ltrimstr($src)) as $project
      | if (.IsMutationTarget | ascii_downcase) == "true" then
          (if (.IsMutatedWeeklyOnly | ascii_downcase) == "true" then "weekly" else "target" end) + " \($project)"
        elif (.IsTestCodeProject | ascii_downcase) != "true" then "opted-out \($project)"
        else empty end' <<<"$result" 2>/dev/null); then
  echo "cannot evaluate the projects of $solution: $result$(cat "$traversal/errors")" >&2
  exit 2
fi

LC_ALL=C sort -k2 <<<"$kinds" | sed '/^$/d'
