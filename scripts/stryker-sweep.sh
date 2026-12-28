#!/usr/bin/env bash
# Usage: scripts/stryker-sweep.sh --project <Name>.csproj [stryker args...]
#
# In the repository the current directory is in, runs `dotnet stryker` from
# src/<Name> against only that project's own unit test project,
# src/<Name>.Tests.Unit (ADR 0010), with src/stryker-config.json passed
# explicitly. Paths in the arguments are relative to src/.
#
# Stryker builds the whole solution it is given, so it gets one of its own,
# src/<Name>/StrykerOutput/<Name>.slnx, restored first: those two projects,
# whose references MSBuild builds with them. In CI that build runs no
# analyzers, which the build job runs. Elsewhere it does: a later local build
# compiles nothing again, and would miss their findings.
#
# The dots reporter's line, a character per tested mutant, is shown as a count
# at most every STRYKER_PROGRESS_SECONDS (default 30) and once at its end.
#
# Without --output the report goes where Stryker would put it, a new
# src/<Name>/StrykerOutput/<time>. When it holds errored mutants (a
# RuntimeError: the test host crashed), Stryker runs once more over their spans
# alone, and their new results replace them in the report's JSON and Markdown
# (`mutation-report retest-args` and `retest`,
# Anichron.Tools.Stryker.ReportRetest). The HTML stays the first run's.
#
# Exit: Stryker's own status, or 1 when --project is missing, the project has
# no unit test project, the restore fails, or Stryker logged that it could not
# analyse a project (it then leaves that project unmutated and still reports a
# score). When that status is 0, still 1 if the report cannot be read for
# errored mutants, or if a retested mutant is not detected.
set -uo pipefail

suffix=.Tests.Unit
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

root=$(git rev-parse --show-toplevel) || exit 1
cd "$root/src" || exit 1

args=("$@")
project=''
for ((i = 0; i < ${#args[@]}; i++)); do
  if [ "${args[i]}" = --project ] && [ $((i + 1)) -lt ${#args[@]} ]; then
    project="${args[i + 1]%.csproj}"
  fi
done

if [ -z "$project" ]; then
  echo '::error::stryker-sweep.sh needs --project <Name>.csproj: every run is one project against its own tests'
  exit 1
fi
tests="$project$suffix/$project$suffix.csproj"
if [ ! -f "$tests" ]; then
  echo "::error::$project has no unit test project ($tests)"
  exit 1
fi
output=''
for ((i = 0; i < ${#args[@]}; i++)); do
  if [ "${args[i]}" = --output ] && [ $((i + 1)) -lt ${#args[@]} ]; then
    output="${args[i + 1]}"
    if [[ "$output" != /* ]]; then
      args[i + 1]="../$output"
      output="$PWD/$output"
    fi
  fi
done
if [ -z "$output" ]; then
  output="$PWD/$project/StrykerOutput/$(date +%Y-%m-%d.%H-%M-%S)"
  args+=(--output "$output")
fi
report="$output/reports/mutation-report.json"
solution="StrykerOutput/$project.slnx"
args+=(--config-file ../stryker-config.json --solution "$solution" --test-project "../$tests")

# say_count: shows show_dots' counts.
say_count() {
  echo "mutation progress: $tested of $total tested, $survived survived, $timed_out timed out, $errored errored"
  shown=$SECONDS
}

# count_mark: adds the mark show_dots holds, if any, to its counts.
count_mark() {
  case "$mark" in
    '') return ;;
    S) survived=$((survived + 1)) ;;
    T) timed_out=$((timed_out + 1)) ;;
    E) errored=$((errored + 1)) ;;
  esac
  mark=''
  tested=$((tested + 1))
  if [ "$tested" -lt "$total" ] && [ $((SECONDS - shown)) -ge "${STRYKER_PROGRESS_SECONDS:-30}" ]; then
    say_count
  fi
}

# show_dots <total>: counts the dots reporter's marks until <total> are in, and
# shows any other text among them. A mark is held until the next character
# tells it from the first letter of a text.
show_dots() {
  local char rest in_dots=false
  total=$1 tested=0 survived=0 timed_out=0 errored=0 mark='' shown=$SECONDS
  while IFS= read -r -n 1 char; do
    case "$char" in
      [.STE])
        count_mark
        mark=$char
        in_dots=true ;;
      $'\e')
        count_mark
        IFS= read -r -dm rest ;;
      '')
        count_mark
        [ "$tested" -lt "$total" ] || break
        $in_dots || echo
        in_dots=false ;;
      *)
        [ "$char" != '[' ] || count_mark
        IFS= read -r rest
        printf '%s\n' "$mark$char$rest"
        mark=''
        in_dots=false ;;
    esac
  done
  count_mark
  say_count
}

# show_output: shows Stryker's output from stdin, its dots as counts.
show_output() {
  local line
  while IFS= read -r line || [ -n "$line" ]; do
    printf '%s\n' "$line"
    if [[ "$line" =~ ([0-9]+)\ +total\ mutants\ will\ be\ tested ]]; then
      show_dots "${BASH_REMATCH[1]}"
    fi
  done
}

# has_errored: whether the first run's report holds an errored mutant: 0 yes, 1 no
# or no report, any other the report cannot be read.
has_errored() {
  [ -f "$report" ] || return 1
  jq -e 'any(.files[].mutants[]; .status == "RuntimeError")' "$report" >/dev/null
}

# retest: tests the report's errored mutants once more and splices their
# results into it.
retest() {
  local lines line retest_args=()
  echo 'mutation retest: the report holds errored mutants; testing them once more'
  lines=$("$here/tools.sh" mutation-report retest-args "$report" -- "${args[@]}") || {
    echo 'The report holds errored mutants, and their retest could not be planned: see the step log.' >"${report%.json}.md"
    return 1
  }
  while IFS= read -r line; do
    retest_args+=("$line")
  done <<<"$lines"
  retested=$(mktemp -d "${TMPDIR:-/tmp}/stryker-retest.XXXXXXXX") || return 1
  (cd "$project" && dotnet stryker "${retest_args[@]}" --output "$retested") 2>&1 | show_output
  "$here/tools.sh" mutation-report retest "$report" "$retested/reports/mutation-report.json"
}

mkdir -p "$project/StrykerOutput" || exit 1
cat >"$project/$solution" <<XML || exit 1
<Solution>
  <Project Path="../../$project/$project.csproj" />
  <Project Path="../../$tests" />
</Solution>
XML
[ "${CI:-}" != true ] || export RunAnalyzers=false
dotnet restore "$project/$solution" || exit 1

log=$(mktemp "${TMPDIR:-/tmp}/stryker-sweep.XXXXXXXX")
retested=''
trap 'rm -rf "$log" ${retested:+"$retested"}' EXIT

(cd "$project" && dotnet stryker "${args[@]}") 2>&1 | tee "$log" | show_output
status=${PIPESTATUS[0]}

if dropped=$(grep -oE 'Analysis of project [^ ]+ failed' "$log"); then
  while IFS= read -r line; do
    echo "::error::Stryker left a project unmutated: $line"
  done <<<"$dropped"
  exit 1
fi
has_errored
case $? in
  0) retest || [ "$status" -ne 0 ] || status=1 ;;
  1) ;;
  *)
    echo "::error::cannot tell whether $report holds errored mutants (above)"
    [ "$status" -ne 0 ] || status=1 ;;
esac
exit "$status"
