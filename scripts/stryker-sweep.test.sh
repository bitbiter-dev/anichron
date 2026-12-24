#!/usr/bin/env bash
# Tests for stryker-sweep.sh. Run: scripts/stryker-sweep.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/stryker-sweep.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/stryker-sweep-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

mkdir -p "$work/bin"
cat >"$work/bin/dotnet" <<'EOF'
#!/usr/bin/env bash
echo "$*" >>"$FAKE_CALLS"
case "$1" in
  restore) exit "${FAKE_RESTORE_STATUS:-0}" ;;
  stryker) echo "in $(basename "$PWD")" >>"$FAKE_CALLS"; printf '%b' "${FAKE_LOG:-}"; exit "${FAKE_STRYKER_STATUS:-0}" ;;
esac
EOF
chmod +x "$work/bin/dotnet"

clean_log='[08:52:01 WRN] Analysis of project Anichron.Core/Anichron.Core.csproj succeeded.\n[08:59:53 INF] The final mutation score is 100.00 %\n'
dropped_log='[08:52:01 WRN] Project Anichron.Worker/Anichron.Worker.csproj simulated build failed. Use the --diag option to have the build log.\n[08:52:01 WRN] Analysis of project Anichron.Worker/Anichron.Worker.csproj failed for frameworks net10.0.\n[08:59:53 INF] The final mutation score is 100.00 %\n'
test_project_log='[01:31:24 WRN] Analysis of project Anichron.Worker.Tests.Unit/Anichron.Worker.Tests.Unit.csproj succeeded but simulated build failed; Stryker may fail later.\n'

run() {
  : >"$work/calls"
  out=$(PATH="$work/bin:$PATH" FAKE_CALLS="$work/calls" "$script" "$@" 2>&1); status=$?
  calls=$(cat "$work/calls")
}

expect() { assert_ran "$1" "$2" "$3" "$status" "$out"; }

echo 'stryker-sweep.sh'

run --output ../mutation
expect 'a run without --project fails' 1 'needs --project'
[ -z "$calls" ] && pass 'nothing runs without --project' \
  || fail 'nothing runs without --project' '' "$calls"

FAKE_LOG="$clean_log" run --project Anichron.Core.csproj -m '**/Anichron.Core/Foo.cs' --output ../mutation
want=$'restore Anichron.slnx\nstryker --project Anichron.Core.csproj -m **/Anichron.Core/Foo.cs --output ../../mutation --config-file ../stryker-config.json --solution ../Anichron.slnx --test-project ../Anichron.Core.Tests.Unit/Anichron.Core.Tests.Unit.csproj\nin Anichron.Core'
[ "$calls" = "$want" ] && pass "a project runs from its folder against its own unit test project" \
  || fail "a project runs from its folder against its own unit test project" "$want" "$calls"

FAKE_LOG="$clean_log" run --project Anichron.Core.csproj --output /abs/mutation
[[ "$calls" == *"--output /abs/mutation "* ]] && pass 'an absolute output path is kept' \
  || fail 'an absolute output path is kept' '--output /abs/mutation' "$calls"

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

FAKE_RESTORE_STATUS=1 run --project Anichron.Core.csproj
expect 'a failed restore fails the sweep' 1 ''
[ "$calls" = 'restore Anichron.slnx' ] && pass 'Stryker does not run after a failed restore' \
  || fail 'Stryker does not run after a failed restore' 'restore Anichron.slnx' "$calls"

finish_tests
