#!/usr/bin/env bash
# Tests for land.sh. Run: scripts/land.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/land.sh"
failures=0
work=$(mktemp -d "${TMPDIR:-/tmp}/land-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }
check() { if eval "$2"; then pass "$1"; else fail "$1" "$2" "${3:-false}"; fi; }

mkdir -p "$work/bin"
cat >"$work/bin/date" <<'EOF'
#!/usr/bin/env bash
if [ "$*" = +%s ]; then cat "$GH_STATE/clock"; else exec /bin/date "$@"; fi
EOF
cat >"$work/bin/sleep" <<'EOF'
#!/usr/bin/env bash
if [ "$*" = "$LAND_MERGE_CALL_SECONDS" ]; then
  until [ -f "$GH_STATE/merge-hung" ]; do /bin/sleep 0.01; done
  exit 0
fi
if [ -f "$GH_STATE/sleep-jump" ]; then
  echo $(($(cat "$GH_STATE/clock") + $(cat "$GH_STATE/sleep-jump"))) >"$GH_STATE/clock"
  rm "$GH_STATE/sleep-jump"
fi
exec /bin/sleep "$@"
EOF
cat >"$work/bin/gh" <<'EOF'
#!/usr/bin/env bash
echo "$*" >>"$GH_STATE/calls"
advance() { echo $(($(cat "$GH_STATE/clock") + $1)) >"$GH_STATE/clock"; }
# The main land.sh shell: the topmost land.sh process below with-lock.sh.
land_pid() {
  local p=$PPID top=''
  while [ "$p" -gt 1 ]; do
    case "$(ps -o args= -p "$p")" in *with-lock.sh*) break ;; *land.sh*) top=$p ;; esac
    p=$(ps -o ppid= -p "$p" | tr -d ' ')
  done
  echo "$top"
}
if [ -f "$GH_STATE/all-fail" ]; then
  advance 300
  echo 'error connecting to api.github.com' >&2
  exit 1
fi
case "$1 $2" in
  'pr list') [ -f "$GH_STATE/pr" ] && jq -c '[select(.state == "OPEN")]' "$GH_STATE/pr" || echo '[]' ;;
  'pr ready')
    draft=false
    [ "${4:-}" = --undo ] && draft=true
    $draft || echo "branch at ready: $(git ls-remote origin refs/heads/feature | cut -f1)" >>"$GH_STATE/pushed-at-ready"
    $draft || [ -f "$GH_STATE/no-ready-event" ] || touch "$GH_STATE/readied"
    jq -c --argjson d "$draft" '.isDraft = $d' "$GH_STATE/pr" >"$GH_STATE/pr.new" && mv "$GH_STATE/pr.new" "$GH_STATE/pr" ;;
  'api --paginate')
    printf '[{"event":"ready_for_review","created_at":"2026-11-12T09:00:00Z"},{"event":"labeled","created_at":"2026-11-13T09:59:00Z"}]\n'
    [ ! -f "$GH_STATE/readied" ] || printf '[{"event":"ready_for_review","created_at":"2026-11-13T10:00:00Z"}]\n' ;;
  'run list')
    if [ -f "$GH_STATE/run-list-fails" ]; then
      left=$(cat "$GH_STATE/run-list-fails")
      if [ -z "$left" ] || [ "$left" -gt 0 ]; then
        [ -z "$left" ] || echo $((left - 1)) >"$GH_STATE/run-list-fails"
        [ ! -f "$GH_STATE/fail-step" ] || advance "$(cat "$GH_STATE/fail-step")"
        if [ -f "$GH_STATE/signal-on-fail" ]; then
          rm "$GH_STATE/signal-on-fail"
          touch "$GH_STATE/all-fail"
          kill -TERM "$(land_pid)"
        fi
        cat "$GH_STATE/run-list-error" >&2 2>/dev/null || echo 'error connecting to api.github.com' >&2
        exit 1
      fi
    fi
    if [ -f "$GH_STATE/no-runs-on-$6" ]; then echo '[]'; exit 0; fi
    if [ -f "$GH_STATE/runs-$4.later" ] && [ -f "$GH_STATE/listed-$4" ]; then cat "$GH_STATE/runs-$4.later"; else touch "$GH_STATE/listed-$4"; cat "$GH_STATE/runs-$4"; fi ;;
  'run view')
    left=$(cat "$GH_STATE/run-$3.pending" 2>/dev/null || echo 0)
    if [ "$left" -gt 0 ] && [[ "${5:-}" == status* ]]; then
      echo $((left - 1)) >"$GH_STATE/run-$3.pending"
      jq -c '.status = "in_progress" | .conclusion = null' "$GH_STATE/run-$3"
    else
      cat "$GH_STATE/run-$3"
    fi ;;
  'pr checks')
    if [ -f "$GH_STATE/no-checks-yet" ]; then
      rm "$GH_STATE/no-checks-yet"
      echo "no required checks reported on the 'feature' branch" >&2
      exit 1
    fi
    cat "$GH_STATE/checks" ;;
  'pr view')
    if [ "${5:-}" = body ]; then
      # body.later replaces body from the second read on.
      file=body
      [ ! -f "$GH_STATE/body.later" ] || [ ! -f "$GH_STATE/body-read" ] || file=body.later
      touch "$GH_STATE/body-read"
      jq -nc --rawfile b "$GH_STATE/$file" '{body: $b}'
      exit 0
    fi
    # merge-state holds one state per view, the last one kept.
    state=$(head -n 1 "$GH_STATE/merge-state")
    if [ "$(wc -l <"$GH_STATE/merge-state")" -gt 1 ]; then
      tail -n +2 "$GH_STATE/merge-state" >"$GH_STATE/merge-state.new" && mv "$GH_STATE/merge-state.new" "$GH_STATE/merge-state"
    fi
    if [ "$state" = BEHIND ] && [ -f "$GH_STATE/on-behind" ]; then
      sh "$GH_STATE/on-behind" >/dev/null 2>&1
      rm "$GH_STATE/on-behind"
    fi
    jq -c --arg m "$state" --arg h "$(git ls-remote origin refs/heads/feature | cut -f1)" --argjson r "$(cat "$GH_STATE/rollup")" \
      '{mergeStateStatus: $m, state, isDraft, headRefOid: $h, statusCheckRollup: $r}' "$GH_STATE/pr" ;;
  'pr merge')
    if [ -f "$GH_STATE/merge-closes" ]; then
      jq -c '.state = "CLOSED"' "$GH_STATE/pr" >"$GH_STATE/pr.new" && mv "$GH_STATE/pr.new" "$GH_STATE/pr"
      exit 1
    fi
    if [ -f "$GH_STATE/merge-hangs" ]; then
      jq -c '.state = "MERGED"' "$GH_STATE/pr" >"$GH_STATE/pr.new" && mv "$GH_STATE/pr.new" "$GH_STATE/pr"
      touch "$GH_STATE/merge-hung"
      [ ! -f "$GH_STATE/merge-signals" ] || kill -TERM "$PPID"
      exec sleep 600
    fi
    if [ -f "$GH_STATE/merge-refused" ]; then
      [ ! -f "$GH_STATE/refusal-step" ] || advance "$(cat "$GH_STATE/refusal-step")"
      exit 1
    fi
    if [ -f "$GH_STATE/merge-refusals" ]; then
      left=$(cat "$GH_STATE/merge-refusals")
      [ "$left" -eq 0 ] || { echo $((left - 1)) >"$GH_STATE/merge-refusals"; exit 1; }
    fi ;;
  *) echo "unexpected gh call: $*" >&2; exit 9 ;;
esac
EOF
cat >"$work/bin/git" <<EOF
#!/usr/bin/env bash
if [ "\$1" = merge-tree ] && [[ " \$* " == *' --quiet '* ]] && [ -f "\$GH_STATE/merge-tree-quiet-says-clean" ]; then exit 0; fi
if [ "\$1" = show ] && [[ " \$* " == *' --remerge-diff '* ]] && [ -f "\$GH_STATE/remerge-diff-fails" ]; then echo 'fatal: remerge-diff failed' >&2; exit 128; fi
exec "$(command -v git)" "\$@"
EOF
chmod +x "$work/bin/gh" "$work/bin/date" "$work/bin/sleep" "$work/bin/git"

run_json() { printf '{"status":"completed","conclusion":"%s","url":"https://ci/%s","createdAt":"%s","jobs":[{"name":"%s","status":"completed","conclusion":"%s"}]}\n' "$2" "$1" "$5" "$3" "$4"; }

git_as_mira() { git -c user.name=mira -c user.email=mira@example.org "$@"; }

# setup <pr-state-json|none> <ci-conclusion> [conflict]
setup() {
  rm -rf "$work/origin.git" "$work/main" "$work/wt" "$work/state" "$work/other"
  mkdir -p "$work/state"
  echo 1800000000 >"$work/state/clock"
  git init -q --bare -b master "$work/origin.git"
  git clone -q "$work/origin.git" "$work/main" 2>/dev/null
  printf 'bin/\n' >"$work/main/.gitignore"
  printf 'one\n' >"$work/main/shared.txt"
  git_as_mira -C "$work/main" add -A
  git_as_mira -C "$work/main" commit -q -m base
  git_as_mira -C "$work/main" push -q origin HEAD:master
  git_as_mira -C "$work/main" worktree add -q "$work/wt" -b feature
  printf 'feature\n' >"$work/wt/feature.txt"
  [ "${3:-}" = conflict ] && printf 'mine\n' >"$work/wt/shared.txt"
  git_as_mira -C "$work/wt" add -A
  git_as_mira -C "$work/wt" commit -q -m feature
  mkdir -p "$work/wt/bin" && echo built >"$work/wt/bin/out"
  [ "${3:-}" = conflict ] || git_as_mira -C "$work/wt" push -q origin feature 2>/dev/null
  head0=$(git -C "$work/wt" rev-parse HEAD)

  git clone -q "$work/origin.git" "$work/other" 2>/dev/null
  if [ "${3:-}" = conflict ]; then printf 'theirs\n' >"$work/other/shared.txt"; else printf 'master\n' >"$work/other/master.txt"; fi
  git_as_mira -C "$work/other" add -A
  git_as_mira -C "$work/other" commit -q -m 'master moved'
  git_as_mira -C "$work/other" push -q origin HEAD:master

  [ "$1" = none ] || echo "$1" >"$work/state/pr"
  printf '[{"databaseId":1,"createdAt":"2026-11-13T09:59:00Z"},{"databaseId":2,"createdAt":"2026-11-13T10:00:05Z"},{"databaseId":3,"createdAt":"2026-11-13T10:00:03Z"}]\n' >"$work/state/runs-ci.yml"
  printf '[{"databaseId":4,"createdAt":"2026-11-13T10:00:04Z"}]\n' >"$work/state/runs-codeql.yml"
  run_json 1 success Changes success 2026-11-13T09:59:00Z >"$work/state/run-1"
  run_json 2 failure Changes skipped 2026-11-13T10:00:05Z >"$work/state/run-2"
  run_json 3 "$2" Changes success 2026-11-13T10:00:03Z >"$work/state/run-3"
  run_json 4 success 'Analyze (C#)' success 2026-11-13T10:00:04Z >"$work/state/run-4"
  echo '[{"name":"CI gate","bucket":"pass"},{"name":"CodeQL","bucket":"pass"}]' >"$work/state/checks"
  echo CLEAN >"$work/state/merge-state"
  echo '[]' >"$work/state/rollup"
  done_body "$head0" '| pr-shape | DONE | done | title and body as shown |' >"$work/state/body"
}

# done_body <reviewed-sha> <rows>: a PR body whose ## Done holds <rows>.
done_body() {
  printf 'Closes #9.\n\n## Summary\n\nWhat it does.\n\n## Done\n\nReviewed at %s.\n\n| Row | Verdict | Claim | Evidence |\n|---|---|---|---|\n%s\n\n## Notes\n\n| Row | Verdict | Claim | Evidence |\n|---|---|---|---|\n| x | MISSING | — | outside ## Done |\n' "$1" "$2"
}

# rollup_check <name> <status> <conclusion> <completedAt>, as statusCheckRollup holds it.
rollup_check() { printf '{"__typename":"CheckRun","name":"%s","status":"%s","conclusion":"%s","completedAt":"%s"}' "$1" "$2" "$3" "$4"; }

# The rollup of a head where CI gate and CodeQL passed, and <extra> checks.
passed() {
  echo "[$(rollup_check 'CI gate' COMPLETED SUCCESS 2026-11-13T10:40:00Z),$(rollup_check CodeQL COMPLETED NEUTRAL 2026-11-13T10:05:00Z)${1:+,$1}]" >"$work/state/rollup"
}

# The branch already on origin with master merged in, so land.sh has nothing to push.
pushed_already() {
  git_as_mira -C "$work/wt" pull -q --no-rebase --no-edit origin master 2>/dev/null
  git_as_mira -C "$work/wt" push -q origin HEAD:feature 2>/dev/null
}

land() {
  (cd "${1:-$work/wt}" && GH_STATE="$work/state" PATH="$work/bin:$PATH" LAND_POLL_SECONDS=0 LAND_TIMEOUT_MINUTES="${2:-0}" LAND_MERGE_SECONDS="${3:-0}" LAND_MERGE_CALL_SECONDS=120 WITH_LOCK_POLL_SECONDS=0 \
    GIT_AUTHOR_NAME=mira GIT_AUTHOR_EMAIL=mira@example.org GIT_COMMITTER_NAME=mira GIT_COMMITTER_EMAIL=mira@example.org \
    "$script" 2>&1)
}

calls() { cat "$work/state/calls" 2>/dev/null; }

# Master gains a commit writing <file> once the PR is first seen BEHIND.
master_moves_when_behind() {
  cat >"$work/state/on-behind" <<HOOK
printf 'master moved\\n' >'$work/other/$1'
git -C '$work/other' add -A
git -C '$work/other' -c user.name=mira -c user.email=mira@example.org commit -q -m 'master moved again'
git -C '$work/other' push -q origin HEAD:master
HOOK
}

echo 'land.sh'

setup '{"number":7,"state":"OPEN","isDraft":false}' success
out=$(land); status=$?
check 'a green PR is merged' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr merge 7 --squash --match-head-commit'* ]]" "exit $status: $out"
merged=$(git -C "$work/origin.git" rev-parse feature)
check 'master is merged in before the push' "git -C '$work/origin.git' merge-base --is-ancestor master feature"
check 'the merge names the pushed commit' "[[ \"\$(calls)\" == *\"--match-head-commit $merged\"* ]]" "$(calls)"
check 'a ready PR stays ready and is pushed' "[[ \"\$(calls)\" != *'pr ready'* ]]" "$(calls)"
check 'the newest run of the pushed commit is waited for, not a draft run or an older one' "[[ \"\$(calls)\" == *'run view 3 --json status'* ]] && [[ \"\$(calls)\" != *'run view 1 --json status'* ]]" "$(calls)"
check 'the worktree is removed, ignored build output included' "[ ! -d '$work/wt' ]"
check 'the local branch is deleted' "! git -C '$work/main' rev-parse --verify --quiet refs/heads/feature >/dev/null"
check 'the remote branch is left to GitHub' "[ -n \"\$(git -C '$work/origin.git' branch --list feature)\" ] && [[ \"\$(calls)\" != *delete* ]]" "$(calls)"
check 'each phase and finished job is announced' "[[ \"\$out\" == *'land: merged origin/master'*'land: pushed feature'*'land: PR #7 is ready'*'land: ci: Changes: success'*'land: codeql: Analyze (C#): success'*'land: every required check passed'*'land: merged PR #7'* ]]" "$out"
check 'the land lock is released' "[ -z \"\$(ls '$work/main/.git/anichron-locks/land.queue')\" ]"

setup none success
out=$(land); status=$?
check 'with no PR, nothing is pushed and the draft PR is asked for' "[ $status -eq 1 ] && [[ \"\$out\" == *'open the draft PR with ## Done first'* ]] && [ \"\$(git -C '$work/origin.git' rev-parse feature)\" = '$head0' ] && [[ \"\$(calls)\" != *'pr create'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' failure
out=$(land); status=$?
check 'a draft PR is marked ready before the push' "[ \"\$(cat '$work/state/pushed-at-ready')\" = 'branch at ready: $head0' ]" "$(cat "$work/state/pushed-at-ready" 2>/dev/null)"
check 'the push waits for the ready runs on the old head' "[[ \"\$(calls)\" == *'pr ready 7'*'run list --workflow ci.yml --commit $head0'*'run list --workflow codeql.yml --commit $head0'* ]]" "$(calls)"
check 'a red CI run is not merged' "[ $status -eq 1 ] && [[ \"\$(calls)\" != *'pr merge'* ]]" "exit $status: $out"
check 'its PR is a draft again' "[ \"\$(tail -1 '$work/state/calls')\" = 'pr ready 7 --undo' ]" "$(calls)"
check 'the failure names the run' "[[ \"\$out\" == *'CI: failure https://ci/3'* ]]" "$out"
check 'the worktree stays' "[ -d '$work/wt' ]"
check 'the land lock is released after a failure' "[ -z \"\$(ls '$work/main/.git/anichron-locks/land.queue')\" ]"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
touch "$work/state/merge-refused"
out=$(land); status=$?
check 'a merge GitHub refuses fails and keeps the worktree' "[ $status -eq 1 ] && [ -d '$work/wt' ]" "exit $status: $out"
check 'a refused merge puts the PR back to draft' "[ \"\$(tail -1 '$work/state/calls')\" = 'pr ready 7 --undo' ]" "$(calls)"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
echo 2 >"$work/state/merge-refusals"
echo BLOCKED >"$work/state/merge-state"
out=$(land "$work/wt" 0 60); status=$?
check 'a merge refused while the PR is BLOCKED is tried again, and merged' "[ $status -eq 0 ] && [ \"\$(grep -c '^pr merge 7' '$work/state/calls')\" -eq 3 ]" "exit $status: $out"
check 'the refusal is announced once' "[ \"\$(grep -c 'GitHub refused the merge of a BLOCKED PR; trying again' <<<\"\$out\")\" -eq 1 ]" "$out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
touch "$work/state/merge-refused"
echo 25 >"$work/state/refusal-step"
echo BLOCKED >"$work/state/merge-state"
out=$(land "$work/wt" 0 60); status=$?
check 'a merge still refused when the window ends puts the PR back to draft' "[ $status -eq 1 ] && [ \"\$(grep -c '^pr merge 7' '$work/state/calls')\" -eq 3 ] && [ \"\$(tail -1 '$work/state/calls')\" = 'pr ready 7 --undo' ]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
echo 1 >"$work/state/merge-refusals"
printf 'CLEAN\nBEHIND\nCLEAN\n' >"$work/state/merge-state"
master_moves_when_behind later.txt
out=$(land "$work/wt" 0 60); status=$?
check 'master moving during the merge merges it in, runs CI again and merges' "[ $status -eq 0 ] && [ \"\$(grep -c '^pr merge 7' '$work/state/calls')\" -eq 2 ] && [ \"\$(grep -c '^run view 3 --json status' '$work/state/calls')\" -eq 2 ] && [[ \"\$out\" == *'master moved while CI ran; merging it in and running CI again'*'land: merged origin/master'*'land: merged PR #7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
touch "$work/state/merge-refused"
printf 'CLEAN\nDIRTY\n' >"$work/state/merge-state"
out=$(land "$work/wt" 0 60); status=$?
check 'a refusal in any other merge state stops at once and names it' "[ $status -eq 1 ] && [ \"\$(grep -c '^pr merge 7' '$work/state/calls')\" -eq 1 ] && [[ \"\$out\" == *'merge state DIRTY'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
touch "$work/state/merge-hangs"
out=$(land); status=$?
check 'a merge call that hangs after GitHub merged is landed and cleaned up' "[ $status -eq 0 ] && [[ \"\$out\" == *'land: merged PR #7'* ]] && [ ! -d '$work/wt' ]" "exit $status: $out"
check 'the hung call is named' "[[ \"\$out\" == *'gh pr merge did not return within 120s'* ]]" "$out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
touch "$work/state/merge-closes"
out=$(land); status=$?
check 'a PR closed when it is merged is not made a draft' "[ $status -eq 1 ] && [[ \"\$out\" == *'PR #7 is closed; not making it a draft'* ]] && [[ \"\$(calls)\" != *'pr ready 7 --undo'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
touch "$work/state/merge-hangs" "$work/state/merge-signals"
out=$(land); status=$?
check 'a stop after the merge makes no draft of the merged PR' "[ $status -eq 3 ] && [[ \"\$out\" == *'PR #7 is merged; not making it a draft'* ]] && [[ \"\$(calls)\" != *'pr ready 7 --undo'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success conflict
before=$(git -C "$work/wt" rev-parse HEAD)
out=$(land); status=$?
check 'a conflict with master stops before pushing' "[ $status -eq 1 ] && [[ \"\$out\" == *'conflicts'* ]] && [ -z \"\$(git -C '$work/origin.git' branch --list feature)\" ]" "exit $status: $out"
check 'the conflicted merge is aborted' "[ \"\$(git -C '$work/wt' rev-parse HEAD)\" = '$before' ] && [ -z \"\$(git -C '$work/wt' status --porcelain)\" ]" "$(git -C "$work/wt" status --short)"
check 'a conflict says how to resolve and review it before landing again' "[[ \"\$out\" == *'run scripts/merge-review.sh and check every hunk'* ]] && [[ \"\$out\" == *'run land.sh again'* ]]" "$out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
git_as_mira -C "$work/wt" fetch -q origin
git_as_mira -C "$work/wt" merge -q --no-ff --no-commit origin/master >/dev/null 2>&1
printf 'edited in the merge\n' >"$work/wt/shared.txt"
git_as_mira -C "$work/wt" commit -qam 'merge master' --no-edit
out=$(land); status=$?
check 'a merge that changes a file neither side changed stops before pushing, naming it' "[ $status -eq 1 ] && [[ \"\$out\" == *'  shared.txt'* ]] && [[ \"\$out\" == *'changes files its sides did not'* ]] && [ \"\$(git -C '$work/origin.git' rev-parse feature)\" = '$head0' ]" "exit $status: $out"

setup '{"number":5,"state":"MERGED","isDraft":false}' success
out=$(land); status=$?
check "a merged PR of a reused branch name is ignored, and the draft PR asked for" "[ $status -eq 1 ] && [[ \"\$out\" == *'open the draft PR with ## Done first'* ]] && [[ \"\$(calls)\" != *'pr create'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' cancelled
printf '[{"databaseId":3,"createdAt":"2026-11-13T10:00:03Z"},{"databaseId":5,"createdAt":"2026-11-13T10:00:06Z"}]\n' >"$work/state/runs-ci.yml.later"
run_json 5 success Changes success 2026-11-13T10:00:06Z >"$work/state/run-5"
out=$(land "$work/wt" 1); status=$?
check 'a run cancelled by a newer ready run gives way to it' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'run view 5 --json status'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' cancelled
out=$(land); status=$?
check 'a cancelled run with no newer one is not merged' "[ $status -eq 1 ] && [[ \"\$(calls)\" != *'pr merge'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
pushed_already
out=$(land); status=$?
check 'with nothing to push, the PR is made a draft and ready again, and that ready run waited for' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr ready 7 --undo'*'pr ready 7'*'run view 3 --json status'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
pushed_already
touch "$work/state/no-ready-event"
out=$(land); status=$?
check "a ready event from an earlier attempt is not taken for this one" "[ $status -eq 1 ] && [[ \"\$out\" == *'ready_for_review event never appeared'* ]] && [[ \"\$(calls)\" != *'run list'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
touch "$work/state/no-runs-on-$head0"
out=$(land); status=$?
check 'ready runs that never start on the old head stop it before the push' "[ $status -eq 1 ] && [[ \"\$out\" == *'never started'* ]] && [ \"\$(git -C '$work/origin.git' rev-parse feature)\" = '$head0' ]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success conflict
git_as_mira -C "$work/wt" push -q origin feature 2>/dev/null
git_as_mira -C "$work/wt" pull -q --no-rebase --no-edit origin master 2>/dev/null
printf 'resolved\n' >"$work/wt/shared.txt"
git_as_mira -C "$work/wt" commit -q -am 'resolve master'
done_body "$(git -C "$work/wt" rev-parse HEAD)" '| pr-shape | DONE | done | shown |' >"$work/state/body"
touch "$work/state/no-runs-on-$head0" "$work/state/merge-tree-quiet-says-clean"
out=$(land); status=$?
check 'an old head that conflicts with master, which GitHub starts no run on, is pushed before the PR is marked ready, even where merge-tree --quiet says it is clean' "[ $status -eq 0 ] && [ \"\$(cat '$work/state/pushed-at-ready')\" = \"branch at ready: \$(git -C '$work/origin.git' rev-parse feature)\" ] && [[ \"\$(calls)\" != *'--commit $head0'* ]] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
echo 1800 >"$work/state/fail-step"
echo 3 >"$work/state/run-list-fails"
out=$(land "$work/wt" 60); status=$?
check 'an outage longer than the timeout does not count towards it, and the PR is merged' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
echo 3600 >"$work/state/fail-step"
echo 10 >"$work/state/run-list-fails"
out=$(land "$work/wt" 60); status=$?
check 'a gh call failing for hours is retried until it answers, and the PR is merged' "[ $status -eq 0 ] && [ \"\$(grep -c '^run list --workflow ci.yml' '$work/state/calls')\" -gt 10 ] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
echo 2 >"$work/state/run-3.pending"
echo 10800 >"$work/state/sleep-jump"
out=$(land "$work/wt" 10); status=$?
check 'a machine asleep during a poll does not time out, and the PR is merged' "[ $status -eq 0 ] && [ \"\$(grep -c '^run view 3 --json status' '$work/state/calls')\" -eq 3 ] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
touch "$work/state/run-list-fails" "$work/state/signal-on-fail"
out=$(land "$work/wt" 60); status=$?
check 'a signal during an outage stops at once, and within the stop deadline' "[ $status -eq 1 ] && [ \"\$(grep -c '^run list' '$work/state/calls')\" -eq 1 ] && [[ \"\$out\" == *'gh pr view still failing; giving up'*'gh pr ready still failing; giving up'*'stopped by a signal'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
touch "$work/state/no-checks-yet"
out=$(land "$work/wt" 1); status=$?
check 'a PR with no checks reported yet waits for them, and is merged' "[ $status -eq 0 ] && [ \"\$(grep -c '^pr checks 7' '$work/state/calls')\" -eq 2 ] && [[ \"\$out\" != *'pr checks failed'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
pushed_already
passed
out=$(land); status=$?
check 'a ready PR whose head already passed is merged without a new run' "[ $status -eq 0 ] && [[ \"\$(calls)\" != *'pr ready'* ]] && [[ \"\$(calls)\" != *'run list'* ]] && [[ \"\$(calls)\" == *\"pr merge 7 --squash --match-head-commit \$(git -C '$work/origin.git' rev-parse feature)\"* ]]" "exit $status: $out"
check 'the skip is announced' "[[ \"\$out\" == *'land: PR #7 already passed CI at '*'; merging'* ]]" "$out"

for variant in \
  "a CI gate that is only neutral|$(rollup_check 'CI gate' COMPLETED NEUTRAL 2026-11-13T11:00:00Z)" \
  "a newer CI gate still running|$(rollup_check 'CI gate' IN_PROGRESS '' '')" \
  "a newer CI gate that failed|$(rollup_check 'CI gate' COMPLETED FAILURE 2026-11-13T11:00:00Z)" \
  "a newer CodeQL that was skipped|$(rollup_check CodeQL COMPLETED SKIPPED 2026-11-13T11:00:00Z)"; do
  setup '{"number":7,"state":"OPEN","isDraft":false}' success
  pushed_already
  passed "${variant#*|}"
  out=$(land); status=$?
  check "a head with ${variant%%|*} is run again" "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr ready 7 --undo'*'pr ready 7'*'run view 3 --json status'* ]]" "exit $status: $out"
done

setup '{"number":7,"state":"OPEN","isDraft":false}' success
pushed_already
echo "[$(rollup_check CodeQL COMPLETED NEUTRAL 2026-11-13T10:05:00Z)]" >"$work/state/rollup"
out=$(land); status=$?
check 'a head with no CI gate is run again' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr ready 7 --undo'*'pr ready 7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
pushed_already
passed
printf 'BEHIND\nCLEAN\n' >"$work/state/merge-state"
out=$(land); status=$?
check 'a passed head that is BEHIND is run again before it is merged' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr ready 7 --undo'*'pr ready 7'*'run view 3 --json status'*'pr merge 7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
passed
out=$(land); status=$?
check 'a passed head with a new commit to push is not merged on that pass' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'run view 3 --json status'* ]] && [[ \"\$out\" != *'already passed'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
passed
touch "$work/state/merge-refused"
out=$(land); status=$?
check 'a stop after every check passed leaves the PR ready, and says so' "[ $status -eq 1 ] && [[ \"\$out\" == *'not merged, PR #7 stays ready: every check passed; run land.sh again.'* ]] && [ \"\$(tail -1 '$work/state/calls')\" != 'pr ready 7 --undo' ]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
echo 3 >"$work/state/run-list-fails"
out=$(land "$work/wt" 1); status=$?
check 'an outage that ends before the timeout is ridden out, and the PR merged' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"
check 'the outage and its end are announced' "[[ \"\$out\" == *'land: gh run list failed; trying again every 0s'*'land: gh run list answers again'* ]]" "$out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
echo 2 >"$work/state/run-list-fails"
echo 'HTTP 502: Bad Gateway (https://api.github.com/graphql)' >"$work/state/run-list-error"
out=$(land "$work/wt" 1); status=$?
check 'a 5xx from GitHub is ridden out like an outage, and the PR merged' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
echo 5 >"$work/state/run-list-fails"
echo 'HTTP 401: Bad credentials (https://api.github.com/graphql)' >"$work/state/run-list-error"
out=$(land "$work/wt" 1); status=$?
check 'a gh failure that is not an outage stops at once and names it' "[ $status -eq 1 ] && [ \"\$(grep -c '^run list' '$work/state/calls')\" -eq 1 ] && [[ \"\$out\" == *'HTTP 401: Bad credentials'*'gh run list failed, and not for want of reaching GitHub'* ]]" "exit $status: $out"
check 'its PR is a draft again, giving up the turn' "[ \"\$(tail -1 '$work/state/calls')\" = 'pr ready 7 --undo' ] && [ -z \"\$(ls '$work/main/.git/anichron-locks/land.queue')\" ]" "$(calls)"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
echo '[{"name":"CI gate","bucket":"pass"},{"name":"CodeQL","bucket":"fail"}]' >"$work/state/checks"
out=$(land); status=$?
check 'a failing required check is not merged, and named' "[ $status -eq 1 ] && [[ \"\$out\" == *'Required checks: CodeQL: fail'* ]] && [[ \"\$(calls)\" != *'pr merge'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
printf 'BEHIND\nCLEAN\n' >"$work/state/merge-state"
master_moves_when_behind later.txt
out=$(land); status=$?
check 'master moving during CI is merged in, pushed, and CI run again before the merge' "[ $status -eq 0 ] && [[ \"\$out\" == *'master moved while CI ran; merging it in and running CI again'*'land: pushed feature'*'land: merged PR #7'* ]] && [ \"\$(grep -c '^pr merge 7' '$work/state/calls')\" -eq 1 ]" "exit $status: $out"
check 'the merged head holds master as it was after CI' "[[ \"\$(calls)\" == *\"--match-head-commit \$(git -C '$work/origin.git' rev-parse feature)\"* ]] && git -C '$work/origin.git' merge-base --is-ancestor master feature" "$(calls)"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
echo BEHIND >"$work/state/merge-state"
master_moves_when_behind feature.txt
out=$(land); status=$?
check 'master moving during CI into a conflict stops, and the PR is a draft again' "[ $status -eq 1 ] && [[ \"\$out\" == *'merging origin/master failed'* ]] && [ \"\$(tail -1 '$work/state/calls')\" = 'pr ready 7 --undo' ] && [[ \"\$(calls)\" != *'pr merge'* ]]" "exit $status: $out"
check 'that conflicted merge is aborted' "[ -z \"\$(git -C '$work/wt' status --porcelain)\" ]" "$(git -C "$work/wt" status --short)"

echo 'land.sh: the ## Done verdict'

# refused_at_once <name> <reason>: land.sh stopped on the verdict before it changed anything on GitHub.
refused_at_once() {
  local reason="$2"
  check "$1" "[ $status -eq 1 ] && [[ \"\$out\" == *\"\$reason\"* ]] && [[ \"\$(calls)\" != *'pr ready'* ]] && [[ \"\$(calls)\" != *'pr merge'* ]] && [ \"\$(git -C '$work/origin.git' rev-parse feature)\" = '$head0' ]" "exit $status: $out"
}

# body_refused <name> <reason> <command>: lands a draft PR whose body <command> writes.
body_refused() {
  setup '{"number":7,"state":"OPEN","isDraft":true}' success
  eval "$3" >"$work/state/body"
  out=$(land); status=$?
  refused_at_once "a body with $1 is refused before anything changes on GitHub" "$2"
}

body_refused 'no ## Done section' 'has no ## Done section' "printf 'Closes #9.\\n\\n## Summary\\n\\nWhat it does.\\n'"
body_refused 'no Reviewed at line' "no 'Reviewed at <sha>.' line" "done_body x '| pr-shape | DONE | done | shown |' | grep -v 'Reviewed at'"
body_refused 'a short sha' "no 'Reviewed at <sha>.' line" "done_body \"\${head0:0:12}\" '| pr-shape | DONE | done | shown |'"
body_refused 'no table' 'no verdict table' "printf '## Done\\n\\nReviewed at %s.\\n\\nAll rows done.\\n' \"\$head0\""
body_refused 'a header in another column order' 'no verdict table' "done_body \"\$head0\" '| pr-shape | DONE | done | shown |' | sed 's/^| Row | Verdict | Claim | Evidence |$/| Row | Claim | Verdict | Evidence |/'"
body_refused 'a table with no rows' 'no verdict table' "done_body \"\$head0\" ''"
body_refused 'a MISSING row' "row adr-0005-row reads 'MISSING', not DONE" "done_body \"\$head0\" $'| pr-shape | DONE | done | shown |\\n| adr-0005-row | MISSING | — | src/A.cs:4 |'"
body_refused 'a WAIVER REJECTED row' "row ui-hands-on-checks reads 'WAIVER REJECTED', not DONE" "done_body \"\$head0\" '| ui-hands-on-checks | WAIVER REJECTED | n/a because it is a refactor | src/Anichron.UI/src/x.ts:3 |'"
body_refused 'an empty verdict' "row pr-shape reads '', not DONE" "done_body \"\$head0\" '| pr-shape |  | done | shown |'"
body_refused 'a reviewed commit not on the branch' 'is not an ancestor of HEAD' "done_body 0123456789abcdef0123456789abcdef01234567 '| pr-shape | DONE | done | shown |'"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
printf 'after review\n' >"$work/wt/after.txt"
git_as_mira -C "$work/wt" add after.txt
git_as_mira -C "$work/wt" commit -q -m 'fix after the review'
after=$(git -C "$work/wt" rev-parse --short HEAD)
out=$(land); status=$?
refused_at_once 'a commit after the reviewed one is refused before anything changes on GitHub' "$after fix after the review"
check 'and asks for another review' "[[ \"\$out\" == *'run the dod-reviewer again'* ]]" "$out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
pushed_already
out=$(land); status=$?
check 'only master merged in after the reviewed commit is landed' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"

# A conflict with master resolved by hand on the branch; sets `resolved` to the merge.
resolve_conflict() {
  git_as_mira -C "$work/wt" pull -q --no-rebase --no-edit origin master 2>/dev/null || true
  printf 'mine\ntheirs\n' >"$work/wt/shared.txt"
  git_as_mira -C "$work/wt" add shared.txt
  git_as_mira -C "$work/wt" commit -q --no-edit
  resolved=$(git -C "$work/wt" rev-parse --short HEAD)
}

setup '{"number":7,"state":"OPEN","isDraft":true}' success conflict
resolve_conflict
out=$(land); status=$?
check 'a conflict resolved after the reviewed commit is refused before anything changes on GitHub, naming the merge' "[ $status -eq 1 ] && [[ \"\$out\" == *\"differ from git's own\"*\": $resolved; run the dod-reviewer again\"* ]] && [[ \"\$(calls)\" != *'pr ready'* ]] && [[ \"\$(calls)\" != *'pr merge'* ]] && ! git -C '$work/origin.git' rev-parse --verify -q feature >/dev/null" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success conflict
resolve_conflict
done_body "$(git -C "$work/wt" rev-parse HEAD)" '| pr-shape | DONE | done | shown |' >"$work/state/body"
out=$(land); status=$?
check 'a conflict resolved before the reviewed commit is landed' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
pushed_already
touch "$work/state/remerge-diff-fails"
out=$(land); status=$?
check 'a merge-review.sh failure is refused with its reason before anything changes on GitHub' "[ $status -eq 1 ] && [[ \"\$out\" == *'fatal: remerge-diff failed'*'scripts/merge-review.sh --resolved failed'* ]] && [[ \"\$(calls)\" != *'pr ready'* ]] && [[ \"\$(calls)\" != *'pr merge'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
done_body "$head0" '| ui-hands-on-checks | DONE | n/a because MISSING from the diff | the diff has no file under src/Anichron.UI/ (a \| b) |' | sed 's/$/\r/' >"$work/state/body"
out=$(land); status=$?
check 'a clean table is landed, CRLF line ends and a MISSING or | in its text included' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"
check 'the body is read before the PR is marked ready, and again before the merge' "[[ \"\$(calls)\" == *'pr view 7 --json body'*'pr ready 7'*'pr view 7 --json body'*'pr merge 7'* ]]" "$(calls)"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
done_body "$head0" $'| pr-shape | DONE | done | title and body as shown |\n| ui-hands-on-checks | DONE | n/a because it only moves a style | ## Ruling https://github.com/o/r/pull/7#issuecomment-1 |' >"$work/state/body"
out=$(land); status=$?
check 'a row a ## Ruling turned into DONE is landed like any DONE row' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
{ printf '## Summary\n\n```markdown\n'; done_body 0123456789abcdef0123456789abcdef01234567 '| pr-shape | MISSING | — | none |'; printf '```\n\n'; done_body "$head0" '| pr-shape | DONE | done | shown |'; } >"$work/state/body"
out=$(land); status=$?
check 'a ## Done block shown in a code fence is not the verdict' "[ $status -eq 0 ] && [[ \"\$(calls)\" == *'pr merge 7'* ]]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
printf 'BEHIND\nCLEAN\n' >"$work/state/merge-state"
master_moves_when_behind later.txt
done_body "$head0" '| pr-shape | MISSING | done | the body has no Closes line |' >"$work/state/body.later"
out=$(land); status=$?
check 'a body edited to MISSING before master moved is refused on the next round, and the PR is a draft again' "[ $status -eq 1 ] && [[ \"\$out\" == *\"row pr-shape reads 'MISSING'\"* ]] && [[ \"\$(calls)\" != *'pr merge'* ]] && [ \"\$(tail -1 '$work/state/calls')\" = 'pr ready 7 --undo' ]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":true}' success
done_body "$head0" '| pr-shape | MISSING | done | the body has no Closes line |' >"$work/state/body.later"
out=$(land); status=$?
check 'a body edited to MISSING while CI ran is not merged, and the PR is a draft again' "[ $status -eq 1 ] && [[ \"\$out\" == *\"row pr-shape reads 'MISSING'\"* ]] && [[ \"\$(calls)\" != *'pr merge'* ]] && [ \"\$(tail -1 '$work/state/calls')\" = 'pr ready 7 --undo' ]" "exit $status: $out"

setup '{"number":7,"state":"OPEN","isDraft":false}' success
pushed_already
passed
done_body "$head0" '| pr-shape | MISSING | done | the body has no Closes line |' >"$work/state/body.later"
out=$(land); status=$?
check 'a head that already passed is not merged when its body was edited to MISSING' "[ $status -eq 1 ] && [[ \"\$out\" == *\"row pr-shape reads 'MISSING'\"* ]] && [[ \"\$(calls)\" != *'pr merge'* ]]" "exit $status: $out"

setup none success
echo dirty >>"$work/wt/feature.txt"
out=$(land); status=$?
check 'uncommitted work is refused' "[ $status -eq 2 ] && [ ! -s '$work/state/calls' ]" "exit $status: $out"

setup none success
out=$(land "$work/main"); status=$?
check 'master is refused' "[ $status -eq 2 ] && [[ \"\$out\" == *'refusing to land master'* ]]" "exit $status: $out"

if [ "$failures" -gt 0 ]; then
  printf '\n%d failure(s)\n' "$failures"
  exit 1
fi
printf '\nall passed\n'
