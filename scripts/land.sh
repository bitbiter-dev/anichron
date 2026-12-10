#!/usr/bin/env bash
# Usage: scripts/land.sh
#
# Lands the current worktree's branch on master, one PR at a time on this
# machine, in the order callers arrive (the `land` lock, scripts/with-lock.sh):
#   1. merges origin/master. A conflict aborts the merge and gives up its turn,
#      so the agent resolves it outside the lock, has it reviewed again
#      (`## Done`, below) and runs land.sh again; a
#      merge on the branch that changes a file only its other side changed,
#      or neither did, stops it (scripts/merge-review.sh);
#   2. checks the PR's `## Done` (below), then marks the branch's open PR
#      ready, waits for the runs that starts on the old head, then pushes (with
#      no open PR it stops: the draft PR comes first; with nothing to push, or
#      an old head that conflicts with master and so gets no run, it pushes
#      first and then marks the PR ready);
#   3. waits for both runs and every required check, reads `## Done` again,
#      and squash-merges. A ready PR with nothing to merge in or push, whose
#      head already passed `CI gate` and `CodeQL` and is not BEHIND, is merged
#      without a new run. When master moved while CI ran, it goes back to 1
#      keeping its turn;
#   4. removes the worktree and the local branch. GitHub deletes the remote
#      branch on merge.
# `## Done` is the dod-reviewer's block, as .claude/docs/definition-of-done.md
# shapes it: every verdict DONE, at a reviewed sha that is an ancestor of HEAD
# and followed only by merges outside origin/master that match git's own merge
# (an empty remerge-diff, so no conflict resolved by hand); a code fence is not
# read.
# Refused at 2 on the first round, it stops with the PR as it was; later, as
# for a failed check.
# Every message starts with `land: `: one line per phase and per finished CI or
# CodeQL job. A `gh` call that cannot reach GitHub, or gets a 5xx, is retried
# until it answers, and the state read again then; only a conflict with master,
# a failed fetch or push, a refused `## Done`, any other `gh` failure, a failed
# run or check, the timeout, a refused merge, or a signal stops it, with the
# reason, and gives up its turn. LAND_POLL_SECONDS is the wait between checks
# (default 30), LAND_TIMEOUT_MINUTES the longest wait for one round of CI and
# the required checks, not counting time asleep or with `gh` failing (default
# 120), LAND_MERGE_SECONDS how long a merge GitHub refuses while it still
# reports the PR BLOCKED or UNKNOWN is tried again (default 300), and
# LAND_MERGE_CALL_SECONDS how long one merge call may take (default 120). After
# a merge call fails or times out, the PR's state decides: a merged PR is
# cleaned up, a closed one stops it.
#
# Exit: 0 merged and cleaned up; 1 not merged, the reason on stderr, and the PR
# a draft again if it had been marked ready and is still open, or still ready
# if its head passed every required check (run land.sh again to merge it); 2
# usage; 3 merged, but cleaning up failed or was stopped.
set -euo pipefail

poll="${LAND_POLL_SECONDS:-30}"
timeout_minutes="${LAND_TIMEOUT_MINUTES:-120}"
merge_seconds="${LAND_MERGE_SECONDS:-300}"
merge_call_seconds="${LAND_MERGE_CALL_SECONDS:-120}"
slack_seconds=120
passed_fields=isDraft,headRefOid,mergeStateStatus,statusCheckRollup
stop_by=''

say() { printf 'land: %s\n' "$*" >&2; }
die() { say "$1"; exit "${2:-1}"; }

# Runs gh, reading `gh pr checks`' "no (required) checks reported" as an empty
# list.
gh_call() {
  local err status=0
  { err=$(gh "$@" 2>&1 >&3 3>&-) || status=$?; } 3>&1
  if [ "$status" -ne 0 ] && [ "$1 $2" = 'pr checks' ] && [[ "$err" == *'checks reported on the'* ]]; then
    echo '[]'
    return
  fi
  [ -z "$err" ] || printf '%s\n' "$err" >&2
  return "$status"
}

# Whether gh's error <err> says GitHub could not be reached or answered with a
# 5xx, rather than refusing the call.
unreachable() {
  grep -Eqi 'error connecting to|dial tcp|no such host|i/o timeout|TLS handshake timeout|connection (refused|reset)|network is unreachable|context deadline exceeded|unexpected EOF|HTTP 5[0-9]{2}' <<<"$1"
}

# Runs gh until it succeeds and sets `answer` to its output, saying when it
# stops and starts answering. A failure other than GitHub being unreachable
# stops land.sh; within back_to_draft, which sets `stop_by`, it returns 1
# instead, as it does once `stop_by` passes. It waits in the calling shell, so a
# signal to the main shell stops it within one poll.
gh_retry() {
  local failed='' err
  until answer=$(gh_call "$@" 2>"$gh_err"); do
    err=$(<"$gh_err")
    [ -z "$err" ] || printf '%s\n' "$err" >&2
    if ! unreachable "$err"; then
      [ -z "$stop_by" ] || return 1
      stop "gh $1 $2 failed, and not for want of reaching GitHub (see above)."
    fi
    [ -z "$stop_by" ] || [ "$(date +%s)" -lt "$stop_by" ] || { say "gh $1 $2 still failing; giving up"; return 1; }
    [ -n "$failed" ] || say "gh $1 $2 failed; trying again every ${poll}s"
    failed=1
    sleep "$poll"
  done
  err=$(<"$gh_err")
  [ -z "$err" ] || printf '%s\n' "$err" >&2
  [ -z "$failed" ] || say "gh $1 $2 answers again"
}

# Moves `deadline` out by whatever the time since the last pass exceeds one poll
# and the slack: time asleep or with gh failing. Sets `last` to now.
tick() {
  local now
  now=$(date +%s)
  [ $((now - last)) -le $((poll + slack_seconds)) ] || deadline=$((deadline + now - last - poll - slack_seconds))
  last=$now
}

# Whether the PR view <view> shows every required check passed at <sha>: the
# PR ready and not BEHIND, and `CI gate` and `CodeQL` each completed, the
# newest of each a success (neutral is how CodeQL passes).
passes() {
  jq -e --arg sha "$2" '
    def newest($name): [.statusCheckRollup[]? | select(.name == $name)]
      | if length > 0 and all(.[]; .status == "COMPLETED") then max_by(.completedAt) else null end;
    . as $pr
    | .headRefOid == $sha and .isDraft == false and .mergeStateStatus != "BEHIND"
      and all("CI gate", "CodeQL"; . as $name | $pr | newest($name) | . != null and (.conclusion == "SUCCESS" or ($name == "CodeQL" and .conclusion == "NEUTRAL")))
  ' <<<"$1" >/dev/null 2>&1
}

# Sets `found` to the newest run of <workflow> on <sha> created since <since>,
# other than the ids in <skip>, whose <root-job> is not skipped as a draft's is.
ready_run() {
  local workflow="$1" sha="$2" since="$3" root_job="$4" skip="$5" runs id
  found=''
  gh_retry run list --workflow "$workflow" --commit "$sha" --event pull_request --json databaseId,createdAt
  runs=$answer
  for id in $(jq -r --arg since "$since" '[.[] | select(.createdAt >= $since)] | sort_by(.createdAt) | reverse | .[].databaseId' <<<"$runs"); do
    [[ " $skip " != *" $id "* ]] || continue
    gh_retry run view "$id" --json jobs
    if jq -e --arg job "$root_job" 'any(.jobs[]; .name == $job and .conclusion != "skipped")' <<<"$answer" >/dev/null; then
      found=$id
      return
    fi
  done
}

# Waits for the ready run of <workflow> until `deadline`, past runs a newer one
# cancelled: a run created after the cancelled one. Sets `outcome` to its
# conclusion and url, or `timed-out`. Runs in the main shell, so a signal stops
# it within one poll.
await_run() {
  local workflow="$1" sha="$2" since="$3" root_job="$4" id='' skip='' run newer reported='' job
  while :; do
    if [ -z "$id" ]; then
      ready_run "$workflow" "$sha" "$since" "$root_job" "$skip"
      id=$found
    fi
    if [ -n "$id" ]; then
      gh_retry run view "$id" --json status,conclusion,url,jobs,createdAt
      run=$answer
      while IFS= read -r job; do
        [ -n "$job" ] || continue
        grep -qxF -- "$job" <<<"$reported" || { say "${workflow%.yml}: $job"; reported="$reported"$'\n'"$job"; }
      done < <(jq -r '.jobs[] | select(.status == "completed" and .conclusion != "skipped") | "\(.name): \(.conclusion)"' <<<"$run")
      if [ "$(jq -r .status <<<"$run")" = completed ]; then
        if [ "$(jq -r .conclusion <<<"$run")" = cancelled ]; then
          ready_run "$workflow" "$sha" "$(jq -r .createdAt <<<"$run")" "$root_job" "$skip $id"
          newer=$found
          if [ -n "$newer" ]; then
            skip="$skip $id"
            id="$newer"
            continue
          fi
        fi
        outcome=$(jq -r '"\(.conclusion) \(.url)"' <<<"$run")
        return
      fi
    fi
    tick
    [ "$last" -lt "$deadline" ] || { outcome="timed-out ${id:-no-run}"; return; }
    sleep "$poll"
  done
}

# Sets `events` to the PR's ready_for_review events, oldest first.
ready_events() {
  gh_retry api --paginate "repos/{owner}/{repo}/issues/$1/events"
  events=$(jq -r '.[] | select(.event == "ready_for_review") | .created_at' <<<"$answer")
}

# Waits for a ready_for_review event beyond the first <seen>; sets `since` to
# its time.
ready_since() {
  local number="$1" seen="$2" events
  while :; do
    ready_events "$number" || return 1
    if [ "$(grep -c . <<<"$events" || true)" -gt "$seen" ]; then
      since=$(tail -n 1 <<<"$events")
      return
    fi
    tick
    [ "$last" -lt "$deadline" ] || { say 'its ready_for_review event never appeared'; return 1; }
    sleep "$poll"
  done
}

# Whether <sha> merges into origin/master cleanly: GitHub starts no
# pull_request run on a head that conflicts with its base.
merges_cleanly() {
  git merge-tree --write-tree origin/master "$1" >/dev/null 2>&1
}

# Waits until <workflow> has a run on <sha> created since <since>.
await_started() {
  local workflow="$1" sha="$2" since="$3"
  while :; do
    gh_retry run list --workflow "$workflow" --commit "$sha" --event pull_request --json createdAt
    jq -e --arg since "$since" 'any(.[]; .createdAt >= $since)' <<<"$answer" >/dev/null && return
    tick
    [ "$last" -lt "$deadline" ] || { say "$workflow never started on $sha"; return 1; }
    sleep "$poll"
  done
}

# Sets `refusal` to why the PR body <body> does not show HEAD done, or to
# nothing (see the header).
done_refusal() {
  local section reviewed rows id verdict after merge resolved=''
  refusal=''
  section=$(tr -d '\r' <<<"$1" | awk '
    /^[[:space:]]*```/ { fence = !fence; next }
    fence { next }
    /^## / { if (inside) exit; if ($0 ~ /^## Done[[:space:]]*$/) { inside = 1; print "## Done" } next }
    inside')
  [ -n "$section" ] || { refusal='its body has no ## Done section'; return; }
  reviewed=$(sed -nE 's/^Reviewed at ([0-9a-f]{40})\.[[:space:]]*$/\1/p' <<<"$section" | head -n 1)
  [ -n "$reviewed" ] || { refusal="## Done has no 'Reviewed at <sha>.' line with the full sha"; return; }
  rows=$(awk -F '|' '
    !table && /^\| Row \| Verdict \| Claim \| Evidence \|[[:space:]]*$/ { table = 1; next }
    table == 1 { if ($0 ~ /^\|[-:| ]+[[:space:]]*$/) { table = 2; next } exit }
    table == 2 {
      if ($0 !~ /^\|/) exit
      id = $2; verdict = $3
      gsub(/^[[:space:]]+|[[:space:]]+$/, "", id); gsub(/^[[:space:]]+|[[:space:]]+$/, "", verdict)
      print id "\t" verdict
    }' <<<"$section")
  [ -n "$rows" ] || { refusal='## Done has no verdict table: the header | Row | Verdict | Claim | Evidence | and a row'; return; }
  while IFS=$'\t' read -r id verdict; do
    [ "$verdict" = DONE ] || { refusal="## Done row $id reads '$verdict', not DONE"; return; }
  done <<<"$rows"
  git merge-base --is-ancestor "$reviewed" HEAD 2>/dev/null \
    || { refusal="the reviewed commit $reviewed is not an ancestor of HEAD"; return; }
  after=$(git rev-list --no-merges --oneline "$reviewed..HEAD" --not origin/master)
  [ -z "$after" ] || { refusal="commits other than merges follow the reviewed one: ${after//$'\n'/; }; run the dod-reviewer again"; return; }
  for merge in $(git rev-list --merges "$reviewed..HEAD" --not origin/master); do
    [ -z "$(git show --remerge-diff --format= "$merge")" ] || resolved="${resolved:+$resolved, }merge $(git rev-parse --short "$merge")"
  done
  [ -z "$resolved" ] || refusal="$resolved after the reviewed commit differs from git's own merge (scripts/merge-review.sh prints it); run the dod-reviewer again"
}

# Runs one merge call of <number> at <sha> for at most merge_call_seconds.
merge_once() {
  local watchdog status
  gh pr merge "$1" --squash --match-head-commit "$2" >/dev/null &
  merging=$!
  (
    trap 'kill "$sleeper" 2>/dev/null' TERM
    sleep "$merge_call_seconds" &
    sleeper=$!
    wait "$sleeper" && kill "$merging"
  ) >/dev/null 2>&1 &
  watchdog=$!
  wait "$merging" && status=0 || status=$?
  kill "$watchdog" 2>/dev/null || true
  merging=''
  [ "$status" -ne 143 ] || say "gh pr merge did not return within ${merge_call_seconds}s"
  return "$status"
}

# Squash-merges <number> at <sha>. A refusal while GitHub reports the PR
# BLOCKED or UNKNOWN is tried again for up to merge_seconds; any other merge
# state stops it, and a PR GitHub reports merged counts as merged. Sets `state`
# to the last merge state read.
merge_pr() {
  local number="$1" sha="$2" refuse_by=$(($(date +%s) + merge_seconds)) refused=''
  until merge_once "$number" "$sha"; do
    gh_retry pr view "$number" --json state,mergeStateStatus
    [ "$(jq -r .state <<<"$answer")" != MERGED ] || return 0
    state=$(jq -r .mergeStateStatus <<<"$answer")
    case "$state" in BLOCKED | UNKNOWN) ;; *) return 1 ;; esac
    [ "$(date +%s)" -lt "$refuse_by" ] || return 1
    [ -n "$refused" ] || say "GitHub refused the merge of a $state PR; trying again every ${poll}s"
    refused=1
    sleep "$poll"
  done
}

# Waits until the required checks are reported and none is pending; sets
# `failing` to each failing one.
await_required() {
  local number="$1"
  while :; do
    gh_retry pr checks "$number" --required --json name,bucket
    if jq -e 'length > 0 and all(.[]; .bucket != "pending")' <<<"$answer" >/dev/null; then
      failing=$(jq -r '.[] | select(.bucket == "fail" or .bucket == "cancel") | "\(.name): \(.bucket)"' <<<"$answer")
      return
    fi
    tick
    [ "$last" -lt "$deadline" ] || { failing='required checks still pending at the timeout'; return; }
    sleep "$poll"
  done
}

main() {
  [ "$#" -eq 0 ] || die 'usage: scripts/land.sh (from the worktree of the branch to land)' 2

  local here branch
  here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
  branch=$(git symbolic-ref --quiet --short HEAD) || die 'not on a branch' 2
  [ "$branch" != master ] || die 'refusing to land master' 2
  [ -z "$(git status --porcelain)" ] || die 'the worktree has uncommitted or untracked files; commit them first' 2

  if [ -z "${LAND_LOCKED:-}" ]; then
    LAND_LOCKED=1 exec "$here/with-lock.sh" land "$here/land.sh"
  fi

  gh_err=$(mktemp "${TMPDIR:-/tmp}/land-gh.XXXXXXXX")
  trap 'rm -f "$gh_err"' EXIT
  local pr number='' draft sha remote round='' events seen head_before_merge ci codeql state view
  merging=''
  back_to_draft() {
    trap - TERM HUP INT
    [ -z "$merging" ] || kill "$merging" 2>/dev/null || true
    stop_by=$(($(date +%s) + 600))
    local view='{}'
    if gh_retry pr view "$number" --json "state,$passed_fields"; then view=$answer; fi
    case "$(jq -r .state <<<"$view")" in
      MERGED) die "PR #$number is merged; not making it a draft, and not cleaned up. $1" 3 ;;
      CLOSED) die "PR #$number is closed; not making it a draft. $1" ;;
    esac
    ! passes "$view" "$sha" || die "not merged, PR #$number stays ready: every check passed; run land.sh again. $1"
    gh_retry pr ready "$number" --undo || say "PR #$number could not be made a draft again"
    die "not merged, PR #$number is a draft again. $1"
  }
  # Stops before the PR is known, and puts it back to draft once it is.
  stop() { if [ -n "$number" ]; then back_to_draft "$1"; else die "$1"; fi; }
  # Reads the PR's body and sets `refusal` (done_refusal).
  read_done() {
    gh_retry pr view "$number" --json body
    done_refusal "$(jq -r .body <<<"$answer")"
  }
  make_ready() {
    ready_events "$number"
    seen=$(grep -c . <<<"$events" || true)
    if [ "$draft" != true ]; then
      gh_retry pr ready "$number" --undo
    fi
    gh_retry pr ready "$number"
    ready_since "$number" "$seen" || back_to_draft 'Its ready event could not be read.'
  }

  while :; do
    head_before_merge=$(git rev-parse HEAD)
    git fetch --quiet origin master || stop 'cannot fetch origin/master'
    if ! git merge --quiet --no-edit origin/master; then
      git merge --abort 2>/dev/null || true
      stop 'merging origin/master failed (see above). Merge it yourself and resolve the conflict, run the tests you touched, run scripts/merge-review.sh and check every hunk it prints against both sides, commit, push, run the dod-reviewer again, and run land.sh again'
    fi
    say "merged origin/master into $branch"
    "$here/merge-review.sh" --check origin/master \
      || stop 'a merge on this branch changes files its sides did not (above): restore them, commit, and run land.sh again'

    last=$(date +%s)
    deadline=$((last + timeout_minutes * 60))
    sha=$(git rev-parse HEAD)
    remote=$(git ls-remote origin "refs/heads/$branch" | cut -f1) || stop "cannot read origin's $branch"
    gh_retry pr list --head "$branch" --state open --json number,isDraft
    pr=$answer
    number=$(jq -r '.[0].number // empty' <<<"$pr")
    draft=$(jq -r '.[0].isDraft // false' <<<"$pr")

    since=''
    [ -n "$number" ] || die "$branch has no open PR: open the draft PR with ## Done first (.claude/docs/definition-of-done.md)"
    read_done
    if [ -n "$refusal" ]; then
      [ -z "$round" ] || back_to_draft "$refusal (.claude/docs/definition-of-done.md)"
      die "not landing PR #$number: $refusal (.claude/docs/definition-of-done.md)"
    fi
    trap 'back_to_draft "land.sh was stopped by a signal."' TERM HUP INT

    view='{}'
    if [ "$draft" = false ] && [ "$head_before_merge" = "$sha" ] && [ "$remote" = "$sha" ]; then
      gh_retry pr view "$number" --json "$passed_fields"
      view=$answer
    fi
    if passes "$view" "$sha"; then
      say "PR #$number already passed CI at $sha; merging"
    else
      if [ "$remote" != "$sha" ]; then
        if [ "$draft" = true ] && merges_cleanly "$remote"; then
          make_ready
          await_started ci.yml "$remote" "$since" && await_started codeql.yml "$remote" "$since" \
            || back_to_draft 'Its ready runs on the old head never started.'
          since=''
          draft=false
        fi
        git push --quiet --set-upstream origin "$branch" || back_to_draft "Pushing $branch failed."
        say "pushed $branch"
        [ "$draft" != true ] || make_ready
      else
        make_ready
      fi
      say "PR #$number is ready at $sha; waiting for CI and CodeQL"

      outcome=''
      await_run ci.yml "$sha" "$since" Changes
      ci="$outcome"
      await_run codeql.yml "$sha" "$since" 'Analyze (C#)'
      codeql="$outcome"
      if [ "${ci%% *}" != success ] || [ "${codeql%% *}" != success ]; then
        back_to_draft "CI: $ci. CodeQL: $codeql"
      fi
      failing=''
      await_required "$number"
      [ -z "$failing" ] || back_to_draft "Required checks: $failing"
      say 'every required check passed'
    fi

    gh_retry pr view "$number" --json mergeStateStatus
    state=$(jq -r .mergeStateStatus <<<"$answer")
    if [ "$state" != BEHIND ]; then
      read_done
      [ -z "$refusal" ] || back_to_draft "$refusal (.claude/docs/definition-of-done.md)"
      merge_pr "$number" "$sha" && break
      [ "$state" = BEHIND ] || back_to_draft "GitHub refused the merge (merge state $state, gh's reason above)."
    fi
    round=again
    say 'master moved while CI ran; merging it in and running CI again'
  done
  trap - TERM HUP INT
  say "merged PR #$number"

  local top main_checkout
  top=$(git rev-parse --show-toplevel) || die "merged PR #$number, but cannot find the worktree to remove" 3
  main_checkout=$(git worktree list --porcelain | awk 'NR == 1 { sub(/^worktree /, ""); print }')
  cd "$main_checkout" || die "merged PR #$number, but cannot reach the main checkout to clean up" 3
  if [ "$top" != "$main_checkout" ]; then
    git worktree remove "$top" || die "merged PR #$number, but removing $top failed" 3
    git branch --quiet -D "$branch" || die "merged PR #$number, but deleting branch $branch failed" 3
  fi
  git fetch --quiet --prune origin || die "merged PR #$number and removed $top, but git fetch --prune failed" 3
  say "removed $top and branch $branch"
  exit 0
}

main "$@"
