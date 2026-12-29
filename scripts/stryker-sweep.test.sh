#!/usr/bin/env bash
# Tests for stryker-sweep.sh. Run: scripts/verify.sh script-tests scripts/stryker-sweep.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/stryker-sweep.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/stryker-sweep-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

# Stryker's run <n>, counted from 1, reports $FAKE_REPORTS/<n>.json, if any. The
# tool answers with FAKE_RETEST_ARGS and the statuses FAKE_ARGS_STATUS and
# FAKE_RETEST_STATUS.
mkdir -p "$work/bin" "$work/reports" "$work/tmp"
cat >"$work/bin/dotnet" <<'EOF'
#!/usr/bin/env bash
case "$1" in
  build | --version) exit 0 ;;
  */Anichron.Tools.dll)
    shift
    echo "tools $*" >>"$FAKE_CALLS"
    case "$2" in
      retest-args) printf '%b' "$FAKE_RETEST_ARGS"; exit "${FAKE_ARGS_STATUS:-0}" ;;
      retest) [ ! -f "$4" ] || echo 'the retest left its report'; exit "${FAKE_RETEST_STATUS:-0}" ;;
    esac ;;
esac
echo "$*" >>"$FAKE_CALLS"
case "$1" in
  restore) cp "$2" "$FAKE_REPORTS/../solution"; exit "${FAKE_RESTORE_STATUS:-0}" ;;
  stryker)
    echo "in $(basename "$PWD")" >>"$FAKE_CALLS"
    echo "${RunAnalyzers:-unset}" >"$FAKE_REPORTS/../analyzers"
    number=$(grep -c '^stryker ' "$FAKE_CALLS")
    while [ "$#" -gt 0 ] && [ "$1" != --output ]; do shift; done
    if [ -f "$FAKE_REPORTS/$number.json" ]; then
      mkdir -p "$2/reports"
      cp "$FAKE_REPORTS/$number.json" "$2/reports/mutation-report.json"
    fi
    printf '%b' "${FAKE_LOG:-}"
    [ "$number" = 1 ] || exit "${FAKE_SECOND_STATUS:-0}"
    exit "${FAKE_STRYKER_STATUS:-0}" ;;
esac
EOF
chmod +x "$work/bin/dotnet"

clean_log='[08:52:01 WRN] Analysis of project Anichron.Core/Anichron.Core.csproj succeeded.\n[08:59:53 INF] The final mutation score is 100.00 %\n'
dropped_log='[08:52:01 WRN] Project Anichron.Worker/Anichron.Worker.csproj simulated build failed. Use the --diag option to have the build log.\n[08:52:01 WRN] Analysis of project Anichron.Worker/Anichron.Worker.csproj failed for frameworks net10.0.\n[08:59:53 INF] The final mutation score is 100.00 %\n'
test_project_log='[01:31:24 WRN] Analysis of project Anichron.Worker.Tests.Unit/Anichron.Worker.Tests.Unit.csproj succeeded but simulated build failed; Stryker may fail later.\n'

run() {
  : >"$work/calls"
  out=$(PATH="$work/bin:$PATH" TMPDIR="$work/tmp" FAKE_CALLS="$work/calls" FAKE_REPORTS="$work/reports" "$script" "$@" 2>&1); status=$?
  calls=$(cat "$work/calls")
}

expect() { assert_ran "$1" "$2" "$3" "$status" "$out"; }

echo 'stryker-sweep.sh'

run --output ../mutation
expect 'a run without --project fails' 1 'needs --project'
[ -z "$calls" ] && pass 'nothing runs without --project' \
  || fail 'nothing runs without --project' '' "$calls"

FAKE_LOG="$clean_log" run --project Anichron.Core.csproj -m '**/Anichron.Core/Foo.cs' --output ../mutation
want=$'restore Anichron.Core/StrykerOutput/Anichron.Core.slnx\nstryker --project Anichron.Core.csproj -m **/Anichron.Core/Foo.cs --output ../../mutation --config-file ../stryker-config.json --solution StrykerOutput/Anichron.Core.slnx --test-project ../Anichron.Core.Tests.Unit/Anichron.Core.Tests.Unit.csproj\nin Anichron.Core'
[ "$calls" = "$want" ] && pass "a project runs from its folder against its own unit test project" \
  || fail "a project runs from its folder against its own unit test project" "$want" "$calls"

src="$(git rev-parse --show-toplevel)/src"
assert_eq 'the solution holds only the project and its unit tests, whose references MSBuild builds with them' \
  "<Solution>
  <Project Path=\"$src/Anichron.Core/Anichron.Core.csproj\" />
  <Project Path=\"$src/Anichron.Core.Tests.Unit/Anichron.Core.Tests.Unit.csproj\" />
</Solution>" "$(cat "$work/solution")"

CI=true FAKE_LOG="$clean_log" run --project Anichron.Core.csproj
assert_eq "in CI the sweep's build runs no analyzers" false "$(cat "$work/analyzers")"
CI='' FAKE_LOG="$clean_log" run --project Anichron.Core.csproj
assert_eq 'elsewhere it runs them' unset "$(cat "$work/analyzers")"

FAKE_LOG="$clean_log" run --project Anichron.Core.csproj --output /abs/mutation
[[ "$calls" == *"--output /abs/mutation "* ]] && pass 'an absolute output path is kept' \
  || fail 'an absolute output path is kept' '--output /abs/mutation' "$calls"

FAKE_LOG="$clean_log" run --project Anichron.Core.csproj
default_output="$(git rev-parse --show-toplevel)/src/Anichron.Core/StrykerOutput/"
output=$(sed -n 's/^stryker .*--output \([^ ]*\) .*/\1/p' <<<"$calls")
if [[ "${output#"$default_output"}" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}\.[0-9]{2}-[0-9]{2}-[0-9]{2}$ ]]; then
  pass "without --output the report goes in a new folder where Stryker's default is"
else
  fail "without --output the report goes in a new folder where Stryker's default is" "$default_output<time>" "$output"
fi

run --project Anichron.Testing.Tests.Unit.csproj
expect 'a project without a unit test project fails' 1 'has no unit test project'
[ -z "$calls" ] && pass 'nothing runs for a project without a unit test project' \
  || fail 'nothing runs for a project without a unit test project' '' "$calls"

FAKE_LOG="$clean_log" FAKE_STRYKER_STATUS=2 run --project Anichron.Core.csproj
expect "Stryker's own failure status is kept" 2 'final mutation score'

FAKE_LOG="$dropped_log" run --project Anichron.Core.csproj
expect 'a project Stryker could not analyse fails the sweep' 1 \
  'left a project unmutated: Analysis of project Anichron.Worker/Anichron.Worker.csproj failed'

FAKE_LOG="$dropped_log" FAKE_STRYKER_STATUS=2 run --project Anichron.Core.csproj
expect 'a dropped project fails with 1 even when the score failed too' 1 'left a project unmutated'

FAKE_LOG="$test_project_log" run --project Anichron.Core.csproj
expect 'a test project whose simulated build failed is not a dropped project' 0 'Stryker may fail later'

to_test='[14:40:35 INF] 5     total mutants will be tested'
done_log='[14:59:09 INF] The final mutation score is 50.00 %'

# expect_shown <label> <what stands for the dots>: the sweep printed the lines
# around the dots as they are, and <what stands for the dots> between them.
expect_shown() { assert_eq "$1" "$to_test"$'\n'"$2"$'\n'"$done_log" "$out"; }

FAKE_LOG="$to_test\n.S.TE\n\n$done_log\n" run --project Anichron.Core.csproj
expect_shown 'the dots become one count at their end' \
  'mutation progress: 5 of 5 tested, 1 survived, 1 timed out, 1 errored'$'\n'

FAKE_LOG="$to_test\n.\\e[38;5;9mS\\e[0m.\\e[38;5;9mT\\e[0m\\e[38;5;11mE\\e[0m\n\n$done_log\n" run --project Anichron.Core.csproj
expect_shown 'coloured marks are counted' \
  'mutation progress: 5 of 5 tested, 1 survived, 1 timed out, 1 errored'$'\n'

FAKE_LOG="$to_test\n.ES..\n\n$done_log\n" STRYKER_PROGRESS_SECONDS=0 run --project Anichron.Core.csproj
expect_shown 'the count is shown each time its interval has passed, past an errored mutant too' \
  'mutation progress: 1 of 5 tested, 0 survived, 0 timed out, 0 errored
mutation progress: 2 of 5 tested, 0 survived, 0 timed out, 1 errored
mutation progress: 3 of 5 tested, 1 survived, 0 timed out, 1 errored
mutation progress: 4 of 5 tested, 1 survived, 0 timed out, 1 errored
mutation progress: 5 of 5 tested, 1 survived, 0 timed out, 1 errored
'

among='[14:45:00 ERR] An error occurred. Stopped
System.IO.IOException: No space left

   at Some.Text()
.NET Exception
Test host
Error'
FAKE_LOG="$to_test\n..$among\n.S.\n\n$done_log\n" run --project Anichron.Core.csproj
expect_shown 'text among the dots is shown as it is and not counted' \
  "$among"$'\n''mutation progress: 5 of 5 tested, 1 survived, 0 timed out, 0 errored'$'\n'

FAKE_LOG="$to_test\n.SStack overflow." FAKE_STRYKER_STATUS=134 run --project Anichron.Core.csproj
assert_eq 'a run that dies among the dots shows its last text and count' \
  "$to_test"$'\n''Stack overflow.'$'\n''mutation progress: 2 of 5 tested, 1 survived, 0 timed out, 0 errored' "$out"
assert_eq "Stryker's status is kept past the count" 134 "$status"

FAKE_LOG="$dropped_log$to_test\n.....\n\n$done_log\n" run --project Anichron.Core.csproj
expect 'a project Stryker could not analyse fails the sweep past the count' 1 'left a project unmutated'

killed='{"files":{"a.cs":{"mutants":[{"id":"1","status":"Killed"}]}}}'
crashed='{"files":{"a.cs":{"mutants":[{"id":"1","status":"Killed"}]},"b.cs":{"mutants":[{"id":"2","status":"RuntimeError"}]}}}'

printf '%s' "$killed" >"$work/reports/1.json"
FAKE_LOG="$clean_log" run --project Anichron.Core.csproj --output "$work/mutation"
expect 'a run without errored mutants passes' 0 'final mutation score'
assert_lacks 'a run without errored mutants never calls the tool' tools "$calls"
assert_eq 'a run without errored mutants runs Stryker once' 1 "$(grep -c '^stryker ' <<<"$calls")"

for unreadable in '{"files":' '{"files":null}' ''; do
  printf '%s' "$unreadable" >"$work/reports/1.json"
  FAKE_LOG="$clean_log" run --project Anichron.Core.csproj --output "$work/mutation"
  expect "a report that cannot be read for errored mutants ('$unreadable') fails the run" 1 'cannot tell whether'
done
FAKE_LOG="$clean_log" FAKE_STRYKER_STATUS=2 run --project Anichron.Core.csproj --output "$work/mutation"
expect "and keeps the run's own failure" 2 'cannot tell whether'

printf '%s' "$crashed" >"$work/reports/1.json"
printf '%s' "$killed" >"$work/reports/2.json"
export FAKE_RETEST_ARGS='--project\nAnichron.Core.csproj\n-m\n/a b/B.cs{4..8}\n'

FAKE_LOG="$clean_log" FAKE_SECOND_STATUS=2 run --project Anichron.Core.csproj --output "$work/mutation"
expect 'a retest that detects its mutants passes, whatever its own score' 0 'the retest left its report'
common='--config-file ../stryker-config.json --solution StrykerOutput/Anichron.Core.slnx --test-project ../Anichron.Core.Tests.Unit/Anichron.Core.Tests.Unit.csproj'
retested=$(sed -n 's/^tools mutation-report retest [^ ]* //p' <<<"$calls")
retested=${retested%/reports/mutation-report.json}
assert_eq 'an errored mutant is retested with the arguments the tool gives, into a folder of its own' \
  "restore Anichron.Core/StrykerOutput/Anichron.Core.slnx
stryker --project Anichron.Core.csproj --output $work/mutation $common
in Anichron.Core
tools mutation-report retest-args $work/mutation/reports/mutation-report.json -- --project Anichron.Core.csproj --output $work/mutation $common
stryker --project Anichron.Core.csproj -m /a b/B.cs{4..8} --output $retested
in Anichron.Core
tools mutation-report retest $work/mutation/reports/mutation-report.json $retested/reports/mutation-report.json" "$calls"
assert_contains "the retest's folder is under TMPDIR" "$work/tmp/" "$retested"
assert_no_path "the retest's folder goes with the run" "$retested"

FAKE_LOG="$clean_log" FAKE_RETEST_STATUS=1 run --project Anichron.Core.csproj --output "$work/mutation"
expect 'a retested mutant that is not detected fails the run' 1 'testing them once more'

FAKE_LOG="$clean_log" FAKE_STRYKER_STATUS=2 run --project Anichron.Core.csproj --output "$work/mutation"
expect "a passing retest keeps the first run's failure" 2 'testing them once more'

FAKE_LOG="$clean_log" FAKE_STRYKER_STATUS=2 FAKE_RETEST_STATUS=1 run --project Anichron.Core.csproj --output "$work/mutation"
expect "a failing retest keeps the first run's status" 2 'testing them once more'

FAKE_LOG="$clean_log" FAKE_ARGS_STATUS=1 run --project Anichron.Core.csproj --output "$work/mutation"
expect 'a retest that cannot be planned fails the run' 1 'testing them once more'
assert_contains_file "a retest that cannot be planned says so in place of the first run's summary" 'could not be planned' "$work/mutation/reports/mutation-report.md"
assert_eq 'a retest that cannot be planned runs no Stryker' 1 "$(grep -c '^stryker ' <<<"$calls")"

from_root=$(printf '../%.0s' {1..40})${work#/}
FAKE_LOG="$clean_log" run --project Anichron.Core.csproj --output "$from_root/relative"
assert_contains 'the report of a relative output is found' "tools mutation-report retest-args $(git rev-parse --show-toplevel)/src/$from_root/relative/reports/mutation-report.json" "$calls"
rm -f "$work/reports"/*.json

FAKE_RESTORE_STATUS=1 run --project Anichron.Core.csproj
expect 'a failed restore fails the sweep' 1 ''
[ "$calls" = 'restore Anichron.Core/StrykerOutput/Anichron.Core.slnx' ] && pass 'Stryker does not run after a failed restore' \
  || fail 'Stryker does not run after a failed restore' 'restore Anichron.Core/StrykerOutput/Anichron.Core.slnx' "$calls"

finish_tests
