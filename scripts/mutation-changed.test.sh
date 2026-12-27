#!/usr/bin/env bash
# Tests for mutation-changed.sh: whether it runs the tool here or hands the run
# to the clone's runner. Run: scripts/mutation-changed.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/mutation-changed-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1
unset ANICHRON_MUTATION_HERE

repo="$work/repo"
git init -q "$repo"
mkdir -p "$repo/scripts"
cp "$here/mutation-changed.sh" "$repo/scripts/"
printf '#!/usr/bin/env bash\nprintf "tool"; printf " <%%s>" "$@"; echo; exit 3\n' >"$repo/scripts/tools.sh"
runner="$work/a runner"
printf '#!/usr/bin/env bash\nprintf "runner"; printf " <%%s>" "$@"; echo; exit 4\n' >"$runner"
chmod +x "$repo/scripts/tools.sh" "$runner"

run() { (cd "$repo" && scripts/mutation-changed.sh "$@"); }
here_run() { (export ANICHRON_MUTATION_HERE=1; run "$@"); }

echo 'mutation-changed.sh'

assert_output 'no runner: the tool runs here' 3 'tool <mutation-changed> <--all>' run --all

git -C "$repo" config anichron.mutationRunner "$runner"
assert_output 'a runner gets the arguments unchanged, and its status is the run'"'"'s' 4 'runner <--base> <a b> <src/A.cs>' run --base 'a b' src/A.cs
assert_output '--print stays here' 3 'tool <mutation-changed> <--all> <--print>' run --all --print
assert_output '--matrix stays here' 3 'tool <mutation-changed> <--matrix>' run --matrix
assert_exit '--help stays here' 0 'Usage: scripts/mutation-changed.sh' run --help
assert_output 'a runner can have the run done here' 3 'tool <mutation-changed> <--all>' here_run --all

git -C "$repo" worktree add -q --orphan -b other "$work/other" 2>/dev/null
mkdir -p "$work/other" && cp -R "$repo/scripts" "$work/other/"
other_run() { (cd "$work/other" && scripts/mutation-changed.sh "$@"); }
assert_output 'every worktree of the clone uses the runner' 4 'runner <--all>' other_run --all

git -C "$repo" config anichron.mutationRunner "$work/gone"
assert_exit 'a missing runner fails the run' 127 "$work/gone" run --all
: >"$work/gone"
assert_exit 'a runner that cannot start fails the run' 126 "$work/gone" run --all

finish_tests
