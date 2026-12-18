# shellcheck shell=bash
# The helper-script tests' harness, sourced by each *.test.sh after it sets
# `here`: `source "$here/test-lib.sh"`. pass and fail print one result and
# count the failures; the assert_* helpers compare and call them. A test ends
# with finish_tests, which prints the summary and exits 1 on a failure.

failures=0

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

# assert_eq <label> <expected> <actual>
assert_eq() { if [ "$2" = "$3" ]; then pass "$1"; else fail "$1" "$2" "$3"; fi; }

# assert_contains <label> <needle> <haystack>
assert_contains() { case "$3" in *"$2"*) pass "$1" ;; *) fail "$1" "output containing '$2'" "$3" ;; esac; }

# assert_lacks <label> <needle> <haystack>
assert_lacks() { case "$3" in *"$2"*) fail "$1" "output without '$2'" "$3" ;; *) pass "$1" ;; esac; }

# assert_exit <label> <status> <needle> <command...>: the command exits with
# <status> (`nonzero` for any failure) and its output, stderr included,
# contains <needle>.
assert_exit() {
  local label="$1" want="$2" needle="$3" out status
  shift 3
  out=$("$@" 2>&1); status=$?
  if [ "$want" = nonzero ] && [ "$status" -ne 0 ] || [ "$status" = "$want" ]; then
    assert_contains "$label" "$needle" "$out"
  else
    fail "$label" "exit $want" "exit $status with: $out"
  fi
}

# assert_output <label> <status> <output> <command...>: the command exits with
# <status> and prints exactly <output>, stderr included.
assert_output() {
  local label="$1" want_status="$2" want="$3" out status
  shift 3
  out=$("$@" 2>&1); status=$?
  if [ "$status" = "$want_status" ] && [ "$out" = "$want" ]; then
    pass "$label"
  else
    fail "$label" "exit $want_status with: $want" "exit $status with: $out"
  fi
}

# file_is <label> <file> <content>
file_is() {
  local label="$1" file="$2" want="$3" actual
  actual=$(cat "$file" 2>/dev/null || echo '<missing>')
  if [ "$actual" = "$want" ]; then pass "$label"; else fail "$label" "$want" "$actual"; fi
}

git_as_mira() { git -c user.name=mira -c user.email=mira@example.org -c init.defaultBranch=master "$@"; }

# assert_passes <label> <command...>
assert_passes() { local label="$1"; shift; assert_exit "$label" 0 '' "$@"; }

# assert_fails <label> <needle> <command...>
assert_fails() { local label="$1" needle="$2"; shift 2; assert_exit "$label" nonzero "$needle" "$@"; }

finish_tests() {
  if [ "$failures" -gt 0 ]; then
    printf '\n%d failure(s)\n' "$failures"
    exit 1
  fi
  printf '\nall passed\n'
}
