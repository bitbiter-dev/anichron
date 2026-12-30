#!/usr/bin/env bash
# Tests for tools-build.sh, on a repository of two worktrees and a fake dotnet.
# Run: scripts/verify.sh script-tests scripts/tools-build.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
# shellcheck source=processes.sh
source "$here/processes.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/tools-build-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

git_as_mira init -q "$work/repo"
repo=$(cd "$work/repo" && git rev-parse --show-toplevel)
project="$repo/src/Anichron.Tools"
builds="$repo/.git/anichron-tools"
queue="$repo/.git/anichron-locks/tools-build.queue"
mkdir -p "$repo/scripts" "$project" "$work/bin" "$queue"
cp "$here/tools-build.sh" "$here/processes.sh" "$here/with-lock.sh" "$repo/scripts/"
echo one >"$project/Program.cs"
echo old >"$project/Gone.cs"
echo '{}' >"$project/packages.lock.json"
echo '*.ignored.cs' >"$repo/.gitignore"
git_as_mira -C "$repo" add -A
git_as_mira -C "$repo" commit -q -m base
git_as_mira -C "$repo" worktree add -q "$work/other" -b other

# Each build adds a line to `built`; `during`, when there, is run once inside it.
echo 1.0.0 >"$work/sdk"
: >"$work/built"
cat >"$work/bin/dotnet" <<FAKE
#!/usr/bin/env bash
set -eu
[ "\$1" != --version ] || exec cat '$work/sdk'
echo "\$*" >>'$work/built'
for argument; do
  case "\$argument" in -p:ArtifactsPath=*) mkdir "\${argument#*=}"; echo "\${argument#*=}" >'$work/artifacts' ;; esac
done
while [ "\$1" != -o ]; do shift; done
if [ -e '$work/during' ]; then
  mv '$work/during' '$work/during.now'
  . '$work/during.now'
fi
cat src/Anichron.Tools/*.cs >"\$2/Anichron.Tools.dll"
FAKE
chmod +x "$work/bin/dotnet"
export PATH="$work/bin:$PATH"

# build [<worktree>]: a call for this test's own process, which stays alive.
build() { "${1:-$repo}/scripts/tools-build.sh" $$; }
# build_and_end: a call for a process that has ended once it returns.
build_and_end() { bash -c '"$1" $$; exit $?' bash "$repo/scripts/tools-build.sh"; }
count() { wc -l <"$work/built" | tr -d ' '; }
leftovers() { find "$builds" -maxdepth 1 -name 'building.*' | sort; }
expire() { touch -t 202001010000 "$1/ready"; }

within_seconds() {
  local deadline=$((SECONDS + $1))
  until eval "$2"; do
    [ "$SECONDS" -lt "$deadline" ] || return 1
    sleep 0.05
  done
}

echo 'tools-build.sh'

first=$(build)
assert_eq 'the first call builds, and prints a finished build' '1 one' "$(count) $(tail -n 1 "$first")"
assert_contains 'a build compiles in its own directory' "$builds/building." "$(cat "$work/artifacts")"
assert_no_path 'and leaves nothing of it in the finished build' "$(dirname "$first")/artifacts"
assert_eq 'an unchanged checkout gets the same build' "$first 1" "$(build) $(count)"
assert_eq 'another worktree with the same sources gets it too' "$first 1" "$(build "$work/other") $(count)"

ln -s "$(identity $$)" "$queue/0000000001"
"$repo/scripts/tools-build.sh" $$ >"$work/hit" 2>&1 &
caller=$!
within_seconds 10 "! kill -0 $caller 2>/dev/null" || kill "$caller"
wait "$caller"
rm "$queue/0000000001"
assert_eq 'a hit does not wait for the lock' "$first" "$(cat "$work/hit")"

# rebuilds <label> <command>: after the command, one call builds and the next does not.
rebuilds() {
  local before path
  before=$(count)
  (cd "$repo" && eval "$2")
  path=$(build)
  assert_eq "$1 is built, once" "$path $((before + 1))" "$(build) $(count)"
}

rebuilds 'an edited source' 'echo two >src/Anichron.Tools/Program.cs'
rebuilds 'a source replaced by an older file' 'echo six >src/Anichron.Tools/Program.cs; touch -t 202001010000 src/Anichron.Tools/Program.cs'
rebuilds 'a deleted source' 'rm src/Anichron.Tools/Gone.cs'
rebuilds 'an untracked source' 'mkdir src/Anichron.Tools/New; echo new >src/Anichron.Tools/New/New.cs'
rebuilds 'an ignored source' 'echo new >src/Anichron.Tools/New.ignored.cs'
rebuilds 'a source under StrykerOutput' 'mkdir src/Anichron.Tools/StrykerOutput; echo new >src/Anichron.Tools/StrykerOutput/New.cs'
rebuilds 'a changed lock file' 'echo "{ }" >src/Anichron.Tools/packages.lock.json'
for file in src/Directory.Build.props src/Directory.Build.targets src/Directory.Packages.props src/.editorconfig \
  src/.globalconfig global.json nuget.config Directory.Build.rsp; do
  rebuilds "a new $file" "echo new >$file"
done
rebuilds 'another SDK' "echo 2.0.0 >'$work/sdk'"
rebuilds 'a changed tools-build.sh' 'echo "# changed" >>scripts/tools-build.sh'

mv "$work/sdk" "$work/sdk.known"
: >"$work/sdk"
assert_contains 'a build by an SDK that names no version is not kept' "$builds/building." "$(build)"
mv "$work/sdk.known" "$work/sdk"

current=$(build)
before=$(count)
echo '{}' >"$project/StrykerOutput/report.json"
assert_eq 'a mutation report changes nothing' "$current $before" "$(build) $(count)"
echo text >"$repo/src/other.txt"
git_as_mira -C "$repo" commit -q --allow-empty -m next
assert_eq 'neither do a commit and a file the build does not read' "$current $before" "$(build) $(count)"

# not_kept <label>: the call that `during` runs in gets a build of its own.
not_kept() {
  local before path again
  before=$(count)
  path=$(build)
  assert_contains "$1: the call gets its build" "$builds/building." "$path"
  assert_file "$1: the build is there" "$path"
  again=$(build)
  assert_eq "$1: the next call builds" "$((before + 2))" "$(count)"
  assert_lacks "$1: and its build is kept" building. "$again"
}

echo three >"$project/Program.cs"
echo 'echo four >src/Anichron.Tools/Program.cs' >"$work/during"
not_kept 'a source edited during the build'
assert_eq 'the kept build has the edit' four "$(grep four "$(build)")"

echo five >"$project/Program.cs"
echo 'echo edit >src/Anichron.Tools/Program.cs; echo five >src/Anichron.Tools/Program.cs' >"$work/during"
not_kept 'a source edited and put back during the build'

echo seven >"$project/Program.cs"
echo 'echo x >src/Anichron.Tools/Brief.cs; rm src/Anichron.Tools/Brief.cs' >"$work/during"
not_kept 'a source added and removed during the build'

echo eight >"$project/Program.cs"
echo 'echo "{ \"restored\": 1 }" >src/Anichron.Tools/packages.lock.json' >"$work/during"
not_kept 'a lock file that restore updated'

echo nine >"$project/Program.cs"
echo 'mkdir src/.artifacts; mkdir src/Anichron.Tools/StrykerOutput/run' >"$work/during"
before=$(count)
path=$(build)
assert_eq 'a build that makes src/.artifacts, beside a mutation run, is kept' "$path $((before + 1))" "$(build) $(count)"

echo twice >"$project/Program.cs"
echo "scripts/tools-build.sh --locked $$ >'$work/beside'" >"$work/during"
path=$(build)
assert_eq 'a build that finds its key taken once it is done uses that one' "$(cat "$work/beside")" "$path"
assert_eq 'and leaves nothing of its own in it' '' "$(find "$(dirname "$path")" -mindepth 1 -name 'building.*')"
assert_eq 'and the next call gets it too' "$path" "$(build)"

echo broken >"$project/Program.cs"
echo 'echo "error CS0001"; exit 1' >"$work/during"
kept=$(leftovers)
out=$(build 2>"$work/errors"); status=$?
assert_eq 'a failed build exits 1 and prints no path' '1 ' "$status $out"
assert_contains 'a failed build shows its output' 'error CS0001' "$(cat "$work/errors")"
assert_eq 'a failed build leaves nothing' "$kept" "$(leftovers)"
before=$(count)
assert_lacks 'the build after a failed one is kept' building. "$(build)"
assert_eq 'the call after a failed build builds' "$((before + 1))" "$(count)"

echo stopped >"$project/Program.cs"
echo "trap 'exit 143' TERM; touch '$work/building'; for _ in {1..200}; do sleep 0.05; done" >"$work/during"
"$repo/scripts/tools-build.sh" $$ >"$work/stopped" 2>/dev/null &
caller=$!
within_seconds 10 "[ -e '$work/building' ]" || fail 'the build to stop starts' started never
kill -TERM "$caller"
wait "$caller"; status=$?
assert_eq 'a build stopped by TERM fails and leaves nothing' "1 $kept" "$status $(cat "$work/stopped")$(leftovers)"

echo killed >"$project/Program.cs"
echo 'kill -KILL $PPID; exit 0' >"$work/during"
out=$(build_and_end 2>/dev/null); status=$?
if [ "$status" -ne 0 ] && [ -z "$out" ]; then pass 'a killed build prints no path'; else fail 'a killed build prints no path' 'a failure' "exit $status, $out"; fi
killed=$(leftovers | grep -vxF "$kept")
assert_contains 'a killed build stays where no call looks' "$builds/building." "$killed"
before=$(count)
assert_lacks 'the build after a killed one is kept' building. "$(build)"
assert_eq 'the call after a killed build builds' "$((before + 1))" "$(count)"
assert_no_path 'and removes what the killed one left' "${killed:-$work}"

current=$(dirname "$(build)")
ln -sfn "$$@gone" "$current/users/$$"
assert_eq "a dead process's mark under the caller's pid is replaced" "$current $(identity $$)" \
  "$(dirname "$(build)") $(readlink "$current/users/$$")"

echo unused >"$project/Program.cs"
unused=$(dirname "$(build_and_end)")
echo recent >"$project/Program.cs"
recent=$(dirname "$(build_and_end)")
echo used >"$project/Program.cs"
used=$(dirname "$(build)")
ln -s "$$@gone" "$used/users/1"
expire "$unused"
expire "$used"
echo sweep >"$project/Program.cs"
build >/dev/null
assert_no_path 'a sweep removes a build unused for a day' "$unused"
assert_file 'a sweep keeps a recent build whose user has ended' "$recent/ready"
assert_file 'a sweep keeps an old build in use' "$used/ready"
assert_eq "a sweep removes an ended process's mark and keeps a live one" "$$" "$(ls "$used/users")"

one_call=$(leftovers | head -n 1)
assert_file 'a sweep keeps the build one running call got' "$one_call/Anichron.Tools.dll"
rm "$one_call/users/$$"
echo 'sweep again' >"$project/Program.cs"
swept=$(dirname "$(build_and_end)")
assert_no_path 'a sweep removes it once its caller has ended' "$one_call"

rm "$swept/ready"
before=$(count)
assert_eq 'a build whose sweep was stopped is found again' "$swept $before" "$(dirname "$(build_and_end)") $(count)"
assert_file 'and is ready again' "$swept/ready"
rm "$recent/ready"
expire "$swept"
echo 'last sweep' >"$project/Program.cs"
build >/dev/null
assert_file 'a sweep makes a build ready that a stopped one left' "$recent/ready"
assert_no_path 'a later sweep can remove a build found again' "$swept"

assert_exit 'no pid is a usage error' 2 usage "$repo/scripts/tools-build.sh"
assert_exit 'a pid that is not a number is a usage error' 2 usage "$repo/scripts/tools-build.sh" 12a
sh -c 'exit 0' &
dead=$!
wait "$dead"
assert_exit 'the pid of a process that has ended is a usage error' 2 'no process' "$repo/scripts/tools-build.sh" "$dead"

cat >"$work/bin/ps" <<'FAKE'
#!/bin/sh
echo "$(/bin/ps "$@") ${LC_ALL:-none}"
FAKE
chmod +x "$work/bin/ps"
echo german >"$project/Program.cs"
german=$(dirname "$(LC_ALL=de_DE.UTF-8 build)")
expire "$german"
echo english >"$project/Program.cs"
LC_ALL=en_US.UTF-8 build >/dev/null
rm "$work/bin/ps"
hash -r
assert_file 'a sweep keeps a build whose user marked it in another locale' "$german/ready"

finish_tests
