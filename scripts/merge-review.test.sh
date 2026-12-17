#!/usr/bin/env bash
# Tests for merge-review.sh. Run: scripts/merge-review.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/merge-review.sh"
failures=0
work=$(mktemp -d "${TMPDIR:-/tmp}/merge-review-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }
check() { if eval "$2"; then pass "$1"; else fail "$1" "$2" "${3:-false}"; fi; }

git_as_mira() { git -c user.name=mira -c user.email=mira@example.org -c init.defaultBranch=master "$@"; }

# setup: master with mine.txt, theirs.txt, shared.txt and calm.txt; a branch
# `feature` that changes mine.txt and shared.txt; master then changes
# theirs.txt and shared.txt. The worktree is on feature, master not merged.
setup() {
  rm -rf "$work/repo"
  git_as_mira init -q "$work/repo"
  cd "$work/repo" || exit 1
  printf 'a\nb\nc\n' >shared.txt
  for f in mine theirs calm; do printf '%s\n' "$f" >"$f.txt"; done
  git_as_mira add . && git_as_mira commit -qm base
  git_as_mira checkout -qb feature
  printf 'mine 2\n' >mine.txt
  printf 'A\nb\nc\n' >shared.txt
  git_as_mira commit -qam feature
  git_as_mira checkout -q master
  printf 'theirs 2\n' >theirs.txt
  printf "${1:-a\nb\nC\n}" >shared.txt
  git_as_mira commit -qam master
  git_as_mira checkout -q feature
}

# stage_with <edit-command>: merges master without committing, runs the edit and stages it.
stage_with() {
  git_as_mira merge -q --no-ff --no-commit master >/dev/null 2>&1
  eval "$1"
  git_as_mira add -A
}

# merge_with <edit-command>: stage_with, then commits.
merge_with() { stage_with "$1" && git_as_mira commit -qm merge --no-edit; }

# rename_on_feature: the branch renames theirs.txt, which master changed.
rename_on_feature() { git_as_mira mv theirs.txt moved.txt && git_as_mira commit -qm rename; }

review() { out=$("$script" "$@" master 2>&1); status=$?; }

echo "clean merges"

setup
merge_with ':'
review
check 'a clean merge passes and prints nothing' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

setup
review
check 'a branch with no merge passes' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

echo "stray changes"

setup
merge_with "printf 'theirs\n' >theirs.txt"
review --check
check 'a merge that drops a change only master made fails and names the file' "[ $status -eq 1 ] && [[ \"\$out\" == *'  theirs.txt'* ]] && [[ \"\$out\" != *mine.txt* ]]" "exit $status: $out"

setup
merge_with "printf 'mine\n' >mine.txt"
review --check
check 'a merge that drops a change only the branch made fails and names the file' "[ $status -eq 1 ] && [[ \"\$out\" == *'  mine.txt'* ]]" "exit $status: $out"

setup
merge_with "printf 'edited\n' >calm.txt"
review --check
check 'a merge that edits a file neither side changed fails and names it' "[ $status -eq 1 ] && [[ \"\$out\" == *'  calm.txt'* ]]" "exit $status: $out"

setup
merge_with "git rm -q calm.txt"
review --check
check 'a merge that deletes a file neither side changed fails and names it' "[ $status -eq 1 ] && [[ \"\$out\" == *'  calm.txt'* ]]" "exit $status: $out"

setup
merge_with "printf 'new\n' >extra.txt"
review --check
check 'a merge that adds a file neither side added fails and names it' "[ $status -eq 1 ] && [[ \"\$out\" == *'  extra.txt'* ]]" "exit $status: $out"

setup
merge_with "printf 'A\nb\nC\nd\n' >shared.txt"
review --check
check 'a change to a file both sides changed is not a stray change' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

setup
rename_on_feature
merge_with ':'
review --check
check 'a clean merge of a file the branch renamed and master changed passes' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

echo "conflicts resolved by hand"

setup 'Z\nb\nc\n'
git_as_mira merge -q master >/dev/null 2>&1
printf 'A\nb\nc\n' >shared.txt
git_as_mira commit -qam merge
review
check 'a resolved conflict passes and prints its remerge-diff' "[ $status -eq 0 ] && [[ \"\$out\" == *'resolved by hand'* ]] && [[ \"\$out\" == *'shared.txt'* ]] && [[ \"\$out\" == *'<<<<<<<'* ]]" "exit $status: $out"
review --check
check '--check prints no remerge-diff' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

setup
merge_with "printf 'A\nb\nC\nd\n' >shared.txt"
review
check 'a hand edit to a file both sides changed is printed for review' "[ $status -eq 0 ] && [[ \"\$out\" == *'resolved by hand'* ]] && [[ \"\$out\" == *'+d'* ]]" "exit $status: $out"
review --resolved
check '--resolved prints only the merge resolved by hand' "[ $status -eq 0 ] && [ \"\$out\" = \"\$(git rev-parse --short HEAD)\" ]" "exit $status: $out"

setup
merge_with ':'
review --resolved
check '--resolved prints nothing for a clean merge' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

setup
merge_with "printf 'edited\n' >calm.txt"
review --resolved
check '--resolved prints a merge that changes a file neither side changed, and does not fail on it' "[ $status -eq 0 ] && [ \"\$out\" = \"\$(git rev-parse --short HEAD)\" ]" "exit $status: $out"

setup
git_as_mira checkout -qb other master~1
printf 'other\n' >other.txt && git_as_mira add other.txt && git_as_mira commit -qm other
git_as_mira checkout -q feature
git_as_mira merge -q --no-edit master other >/dev/null 2>&1
review --resolved
check '--resolved prints a merge of more than two parents, which it cannot compare with git'"'"'s own' "[ $status -eq 0 ] && [ \"\$out\" = \"\$(git rev-parse --short HEAD)\" ]" "exit $status: $out"

echo "--staged (pre-commit)"

staged() { out=$("$script" --staged 2>&1); status=$?; }

setup
printf 'later\n' >calm.txt && git_as_mira add calm.txt
staged
check '--staged passes a commit that concludes no merge' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

setup
stage_with ':'
staged
check '--staged passes a merge staged as git merged it' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

setup 'Z\nb\nc\n'
git_as_mira merge -q master >/dev/null 2>&1
printf 'A\nb\nc\n' >shared.txt && git_as_mira add shared.txt
staged
check '--staged passes a merge whose conflict is resolved' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

setup
stage_with "printf 'edited\n' >calm.txt"
staged
check '--staged fails a merge that edits a file neither side changed, names it and says to commit the fix after' "[ $status -eq 1 ] && [[ \"\$out\" == *'  calm.txt'* ]] && [[ \"\$out\" == *'after'* ]]" "exit $status: $out"

setup
stage_with "printf 'theirs\n' >theirs.txt"
staged
check '--staged fails a merge that changes a file only master changed' "[ $status -eq 1 ] && [[ \"\$out\" == *'  theirs.txt'* ]] && [[ \"\$out\" != *mine.txt* ]]" "exit $status: $out"

setup
rename_on_feature
stage_with ':'
staged
check '--staged passes a merge of a file the branch renamed and master changed' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

setup
git_as_mira checkout -qb other master~1
printf 'other\n' >other.txt && git_as_mira add other.txt && git_as_mira commit -qm other
git_as_mira checkout -q feature
git_as_mira merge -q --no-commit master other >/dev/null 2>&1
staged
check '--staged leaves a merge of more than two heads to land.sh' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

echo "range"

setup
merge_with "printf 'theirs\n' >theirs.txt"
review_base=$(git rev-parse HEAD)
printf 'later\n' >later.txt && git_as_mira add later.txt && git_as_mira commit -qm later
out=$("$script" --check "$review_base" 2>&1); status=$?
check 'merges before <base> are not reviewed' "[ $status -eq 0 ] && [ -z \"\$out\" ]" "exit $status: $out"

echo "git failures"

setup
merge_with ':'
review --check no-such-ref
check '--check fails when git cannot list the merges' "[ $status -ne 0 ] && [[ \"\$out\" == *no-such-ref* ]]" "exit $status: $out"
out=$("$script" --resolved no-such-ref 2>&1); status=$?
check '--resolved fails when git cannot list the merges' "[ $status -ne 0 ] && [[ \"\$out\" == *no-such-ref* ]]" "exit $status: $out"

real_git=$(command -v git)
mkdir -p "$work/bin"
cat >"$work/bin/git" <<EOF
#!/usr/bin/env bash
if [ "\$1" = "\$BREAK" ]; then echo "fatal: \$1 broke" >&2; exit 128; fi
exec "$real_git" "\$@"
EOF
chmod +x "$work/bin/git"

for broken in merge-tree merge-base diff; do
  setup
  merge_with ':'
  out=$(BREAK=$broken PATH="$work/bin:$PATH" "$script" --check master 2>&1); status=$?
  check "--check fails when git $broken errors" "[ $status -ne 0 ] && [[ \"\$out\" == *'$broken broke'* ]]" "exit $status: $out"

  setup
  stage_with ':'
  out=$(BREAK=$broken PATH="$work/bin:$PATH" "$script" --staged 2>&1); status=$?
  check "--staged fails when git $broken errors" "[ $status -ne 0 ] && [[ \"\$out\" == *'$broken broke'* ]]" "exit $status: $out"
done

echo
if [ "$failures" -eq 0 ]; then echo 'all merge-review.sh tests passed'; else echo "$failures merge-review.sh test(s) failed"; exit 1; fi
