#!/usr/bin/env bash
# Tests for issue-label-guard.sh. Run: scripts/verify.sh script-tests scripts/issue-label-guard.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/issue-label-guard.sh"

# hook <command>: the hook's exit status and stderr for a Bash call
hook() {
  jq -n --arg c "$1" '{tool_name: "Bash", tool_input: {command: $c}}' | { "$script" >/dev/null; } 2>&1
}

expect_allowed() { assert_exit "$1" 0 '' hook "$2"; }

expect_blocked() { assert_exit "$1" 2 'design-process.md' hook "$2"; }

echo 'issue-label-guard.sh'

expect_blocked 'no label' 'gh issue create --title "A bug" --body "Broken."'
expect_blocked 'only other labels' 'gh issue create --title A --label bug --label alpha'
expect_blocked 'two state labels' 'gh issue create --title A --label needs-triage,ready-for-agent'
expect_blocked 'after cd &&' 'cd /repo && gh issue create --title A --body-file x.md'
expect_blocked 'after a pipe' 'cat body.md | gh issue create --title A --body-file -'
expect_blocked 'an idea with a state label' 'gh issue create --title A --label idea --label needs-triage'
expect_blocked 'inside a command substitution' 'url=$(gh issue create --title A --body x)'
expect_blocked 'inside a quoted substitution' 'url="$(gh issue create --title A --body x)"'
expect_blocked 'after a heredoc with an apostrophe' $'cat > body.md <<\'X\'\nIt\'s broken.\nX\ngh issue create --title A --body-file body.md'
expect_blocked 'the new alias' 'gh issue new --title A'
expect_blocked 'after an environment variable' 'GH_REPO=o/r gh issue create --title A'
expect_blocked 'after -R' 'gh -R owner/repo issue create --title A'
expect_blocked 'after --repo=' 'gh --repo=owner/repo issue create --title A --label bug'
expect_blocked 'with -R between issue and create' 'gh issue -R owner/repo create --title A'
expect_blocked 'a label named only in the body' 'gh issue create --title A --body "add --label needs-triage later"'

expect_allowed 'a state label' 'gh issue create --title A --label ready-for-agent --label alpha'
expect_allowed 'a quoted state label' 'gh issue create --title A --label "needs-design"'
expect_allowed 'a state label with =' 'gh issue create --title A --label=needs-triage'
expect_allowed 'a state label with -l' 'gh issue create --title A -l bug -l needs-triage'
expect_allowed 'a state label bundled with -l' 'gh issue create --title A -lready-for-agent'
expect_allowed 'a state label bundled with -l=' 'gh issue create --title A -l=needs-triage'
expect_allowed 'a state label after -R' 'gh -R owner/repo issue create --title A --label needs-triage'
expect_allowed 'a state label after -Rowner/repo' 'gh -Rowner/repo issue create --title A -l needs-triage'
expect_allowed 'a state label in a comma list' 'gh issue create --title A --label "alpha,ready-for-agent"'
expect_allowed 'an idea' 'gh issue create --title A --label idea'
expect_allowed 'a wayfinder issue' 'gh issue create --title A --label wayfinder:map'
expect_blocked 'a wayfinder issue with a state label' 'gh issue create --title A --label wayfinder:task --label ready-for-agent'
expect_allowed 'one state label given twice' 'gh issue create --title A --label needs-triage --label needs-triage'
expect_allowed 'an escaped quote inside double quotes' 'gh issue create --title "say \"hi; there\"" --label needs-triage'
expect_allowed 'a separator inside quotes' 'gh issue create --title "a; b | c" --label needs-triage'
expect_allowed 'a label after a line continuation' $'gh issue create --title A \\\n  --label needs-design'
expect_allowed 'the command named in a search' "grep -rn 'gh issue create' docs"
expect_allowed 'the command named in a heredoc' $'cat > body.md <<\'X\'\nRun `gh issue create` with a label.\nX'
expect_allowed 'the command on a line of a heredoc' $'cat > body.md <<\'X\'\ngh issue create --title A\nX'
expect_allowed 'a state label after a body from a heredoc' $'gh issue create --title A --body "$(cat <<\'X\'\nIt\'s "broken"; (see\nX\n)" --label needs-triage'
expect_allowed 'a state label after an unquoted substitution' 'gh issue create --title $(cat title) --label needs-triage'
expect_allowed 'another gh command' 'gh issue edit 5 --add-label bug'

out=$(echo 'not json' | "$script" 2>&1); status=$?
if [ "$status" -eq 0 ]; then pass 'malformed input passes'; else fail 'malformed input passes' 0 "$status: $out"; fi

out=$(jq -n '{tool_name: "Read", tool_input: {file_path: "x"}}' | "$script" 2>&1); status=$?
if [ "$status" -eq 0 ]; then pass 'another tool passes'; else fail 'another tool passes' 0 "$status: $out"; fi

finish_tests
