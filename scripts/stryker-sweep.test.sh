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

# expect_lines <label> <lines>: what the sweep printed is exactly <lines>.
expect_lines() {
  [ "$out" = "$2" ] && pass "$1" || fail "$1" "$2" "$out"
}

to_test='[14:40:35 INF] 4     total mutants will be tested'
done_log='[14:59:09 INF] The final mutation score is 50.00 %'

FAKE_LOG="$to_test\n.\\e[38;5;9mS\\e[0mT.\n\n$done_log\n" run --project Anichron.Core.csproj
expect_lines 'the dots become one count at their end' \
  "$to_test"$'\n'"mutation progress: 4 of 4 tested, 1 survived, 1 timed out"$'\n'"$done_log"

FAKE_LOG="$to_test\n.S..\n\n$done_log\n" STRYKER_PROGRESS_SECONDS=0 run --project Anichron.Core.csproj
expect_lines 'the count is shown each time its interval has passed' "$to_test
mutation progress: 1 of 4 tested, 0 survived, 0 timed out
mutation progress: 2 of 4 tested, 1 survived, 0 timed out
mutation progress: 3 of 4 tested, 1 survived, 0 timed out
mutation progress: 4 of 4 tested, 1 survived, 0 timed out
$done_log"

warning='[14:45:00 WRN] Test host. Stopped'
FAKE_LOG="$to_test\n..$warning\n.\n\n$done_log\n" run --project Anichron.Core.csproj
expect_lines 'a log line among the dots is shown and not counted' \
  "$to_test"$'\n'"$warning"$'\n'"mutation progress: 3 of 4 tested, 0 survived, 0 timed out"$'\n'"$done_log"

FAKE_LOG="$to_test\n..\n\nSome Text...\nno newline" FAKE_STRYKER_STATUS=2 run --project Anichron.Core.csproj
expect_lines 'nothing after the dots is counted or lost' \
  "$to_test"$'\n'"mutation progress: 2 of 4 tested, 0 survived, 0 timed out"$'\n''Some Text...'$'\n''no newline'
expect "Stryker's status is kept past the count" 2 'no newline'

FAKE_RESTORE_STATUS=1 run --project Anichron.Core.csproj
expect 'a failed restore fails the sweep' 1 ''
[ "$calls" = 'restore Anichron.slnx' ] && pass 'Stryker does not run after a failed restore' \
  || fail 'Stryker does not run after a failed restore' 'restore Anichron.slnx' "$calls"

finish_tests
