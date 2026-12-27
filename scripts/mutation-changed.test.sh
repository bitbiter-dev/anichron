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

run_in() { (cd "$1" && shift && scripts/mutation-changed.sh "$@"); }
run() { run_in "$repo" "$@"; }
run_in_place() { (export ANICHRON_MUTATION_HERE=1; run "$@"); }

echo 'mutation-changed.sh'

assert_output 'no runner: the tool runs here' 3 'tool <mutation-changed> <--all>' run --all

git -C "$repo" config anichron.mutationRunner "$runner"
assert_output 'a runner gets the arguments unchanged, and its status is the run'"'"'s' 4 'runner <--base> <a b> <src/A.cs>' run --base 'a b' src/A.cs
assert_output '--print stays here' 3 'tool <mutation-changed> <--all> <--print>' run --all --print
assert_output '--matrix stays here' 3 'tool <mutation-changed> <--matrix>' run --matrix
assert_exit '--help stays here' 0 'Usage: scripts/mutation-changed.sh' run --help
assert_output 'a runner can have the run done here' 3 'tool <mutation-changed> <--all>' run_in_place --all

git -C "$repo" -c user.name=mira -c user.email=mira@example.com commit -q --allow-empty -m base
git -C "$repo" worktree add -q "$work/other"
cp -R "$repo/scripts" "$work/other/"
assert_output 'every worktree of the clone uses the runner' 4 'runner <--all>' run_in "$work/other" --all

git -C "$repo" config anichron.mutationRunner "$work/gone"
assert_exit 'a missing runner fails the run' 127 "$work/gone" run --all
: >"$work/gone"
assert_exit 'a runner that cannot start fails the run' 126 "$work/gone" run --all

git -C "$repo" config anichron.mutationRunner '~nosuchuser/run'
assert_exit 'an unreadable setting fails the run' 1 'cannot read anichron.mutationRunner' run --all
git -C "$repo" config anichron.mutationRunner ''
assert_output 'an empty setting is none' 3 'tool <mutation-changed> <--all>' run --all

finish_tests
