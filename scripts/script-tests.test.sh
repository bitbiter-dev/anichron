#!/usr/bin/env bash
# Tests for script-tests.sh. Run: scripts/script-tests.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/script-tests.sh"
failures=0
work=$(mktemp -d "${TMPDIR:-/tmp}/script-tests-test.XXXXXXXX") \
  || { echo 'could not create a temp dir' >&2; exit 1; }
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }
assert_eq() { if [ "$2" = "$3" ]; then pass "$1"; else fail "$1" "$2" "$3"; fi; }
assert_contains() { case "$3" in *"$2"*) pass "$1" ;; *) fail "$1" "output containing '$2'" "$3" ;; esac; }
assert_lacks() { case "$3" in *"$2"*) fail "$1" "output without '$2'" "$3" ;; *) pass "$1" ;; esac; }

# A test file in <dir> that marks itself running while it goes, records how
# many files were running when it started, prints <output> and exits <status>.
# [body] runs before it finishes.
fake() {
  local dir="$1" name="$2" output="$3" status="$4" body="${5:-}"
  mkdir -p "$dir"
  cat >"$dir/$name" <<EOF
#!/usr/bin/env bash
touch "$dir/running.$name"
ls "$dir" | grep -c '^running\.' >>"$dir/overlaps"
$body
echo '$output'
rm "$dir/running.$name"
exit $status
EOF
  chmod +x "$dir/$name"
}

echo 'script-tests.sh'

dir="$work/mixed"
fake "$dir" a.test.sh 'a says hello' 0
fake "$dir" b.test.sh 'b says why' 3
fake "$dir" ui-c.test.sh 'c of the UI' 0
fake "$dir" helper.sh 'not a test' 0
out=$("$script" "$dir" 2>&1); status=$?
assert_eq 'a failed file exits 1' 1 "$status"
assert_contains "prints a passing file's output" 'a says hello' "$out"
assert_contains "prints a failing file's output" 'b says why' "$out"
assert_contains 'names the failed file and its exit status' 'b.test.sh (exit 3)' "$out"
assert_lacks 'runs no UI test by default' 'c of the UI' "$out"
assert_lacks 'runs only *.test.sh' 'not a test' "$out"

out=$("$script" --ui "$dir" 2>&1); status=$?
assert_eq '--ui exits 0 when its files pass' 0 "$status"
assert_contains '--ui runs the UI tests' 'c of the UI' "$out"
assert_lacks '--ui runs nothing else' 'a says hello' "$out"

dir="$work/parallel"
# Each waits a bounded while for the other to start.
meet() { printf 'touch %q; for _ in $(seq 500); do [ -e %q ] && exit 0; sleep 0.02; done; echo alone; exit 1' "$work/$1.started" "$work/$2.started"; }
fake "$dir" p1.test.sh 'p1 met p2' 0 "( $(meet p1 p2) ) || exit 1"
fake "$dir" p2.test.sh 'p2 met p1' 0 "( $(meet p2 p1) ) || exit 1
# script-tests: serial"
out=$(SCRIPT_TESTS_JOBS=2 "$script" "$dir" 2>&1); status=$?
assert_eq 'files run side by side, the serial marker read only in the header' 0 "$status"

dir="$work/interrupt"
fake "$dir" i.test.sh 'interrupted' 0 "sh -c 'kill -INT \$\$; exit 0'; [ \$? -eq 130 ] || { echo 'Ctrl-C ignored'; exit 1; }"
out=$("$script" "$dir" 2>&1); status=$?
assert_eq 'a file can be interrupted with Ctrl-C, as when run alone' 0 "$status"

dir="$work/serial"
for name in a b c d; do fake "$dir" "$name.test.sh" "$name" 0 "echo done >>'$dir/finished'"; done
fake "$dir" 0-s.test.sh 'ran alone' 0 "[ \"\$(tail -n 1 '$dir/overlaps')\" = 1 ] && [ \"\$(wc -l <'$dir/finished' | tr -d ' ')\" = 4 ] || { echo 'overlapped'; exit 1; }"
sed -i.bak '2i\
# script-tests: serial
' "$dir/0-s.test.sh" && rm "$dir/0-s.test.sh.bak"
out=$(SCRIPT_TESTS_JOBS=4 "$script" "$dir" 2>&1); status=$?
assert_eq 'a serial file runs alone' 0 "$status"
assert_contains 'and its output is printed' 'ran alone' "$out"

dir="$work/stdin"
fake "$dir" r.test.sh 'read nothing' 0 "read -r line && { echo \"read \$line\"; exit 1; }"
out=$(echo typed | "$script" "$dir" 2>&1); status=$?
assert_eq 'a file reads no input' 0 "$status"

dir="$work/limited"
for name in a b c; do fake "$dir" "$name.test.sh" "$name" 0; done
SCRIPT_TESTS_JOBS=1 "$script" "$dir" >/dev/null 2>&1
assert_eq 'SCRIPT_TESTS_JOBS caps the files running at once' 1 "$(sort -n "$dir/overlaps" | tail -n 1)"

out=$("$script" "$work/nowhere" 2>&1); status=$?
assert_eq 'a directory without tests exits 2' 2 "$status"

out=$("$script" --nope 2>&1); status=$?
assert_eq 'an unknown option exits 2' 2 "$status"

echo
if [ "$failures" -eq 0 ]; then
  echo 'all script-tests tests passed'
else
  echo "$failures script-tests test(s) failed"
  exit 1
fi
