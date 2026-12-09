#!/usr/bin/env bash
# Tests for stryker-sweep.sh. Run: scripts/stryker-sweep.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/stryker-sweep.sh"
failures=0
work=$(mktemp -d "${TMPDIR:-/tmp}/stryker-sweep-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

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

expect() {
  local label="$1" want_status="$2" needle="$3"
  if [ "$status" -ne "$want_status" ]; then
    fail "$label" "exit $want_status" "exit $status with: $out"
  elif [[ "$out" != *"$needle"* ]]; then
    fail "$label" "output containing '$needle'" "$out"
  else
    pass "$label"
  fi
}

echo 'stryker-sweep.sh'

run --subject-of Anichron.Core.Tests.Unit/Data/FooTests.cs
[ "$out" = Anichron.Core ] && [ -z "$calls" ] && pass 'a unit test path names its project, running nothing' \
  || fail 'a unit test path names its project, running nothing' 'Anichron.Core' "$out / $calls"

run --subject-of Anichron.Core/Data/Foo.cs
[ "$status" -eq 0 ] && [ -z "$out" ] && pass 'a source path names no project' \
  || fail 'a source path names no project' 'exit 0, no output' "exit $status: $out"

run --subject-of Anichron.Core.Tests.Integration/FooTests.cs
[ -z "$out" ] && pass 'an integration test path names no project' \
  || fail 'an integration test path names no project' '' "$out"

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

FAKE_RESTORE_STATUS=1 run --project Anichron.Core.csproj
expect 'a failed restore fails the sweep' 1 ''
[ "$calls" = 'restore Anichron.slnx' ] && pass 'Stryker does not run after a failed restore' \
  || fail 'Stryker does not run after a failed restore' 'restore Anichron.slnx' "$calls"

if [ "$failures" -gt 0 ]; then
  printf '\n%d failure(s)\n' "$failures"
  exit 1
fi
printf '\nall passed\n'
