#!/usr/bin/env bash
# Tests for changed-areas.sh. Run: scripts/verify.sh script-tests scripts/changed-areas.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/changed-areas.sh"

# assert_areas <label> <expected-output> <event> [changed-path ...]
areas() { local event="$1"; shift; printf '%s\n' "$@" | sed '/^$/d' | "$script" "$event"; }
assert_areas() { local label="$1" expected="$2"; shift 2; assert_output "$label" 0 "$expected" areas "$@"; }

echo "pull requests"

assert_areas 'a change only under the UI leaves the backend unchanged' 'backend=false' \
  pull_request src/Anichron.UI/src/app/router.tsx src/Anichron.UI/vite.config.ts
assert_areas 'a backend change marks the backend changed' 'backend=true' \
  pull_request src/Anichron.API/Program.cs
assert_areas 'a change to both marks the backend changed' 'backend=true' \
  pull_request src/Anichron.UI/index.html src/Anichron.Core/AnichronDbContext.cs
assert_areas 'a shared file outside both areas marks the backend changed' 'backend=true' \
  pull_request src/Anichron.UI/index.html .github/workflows/ci.yml
assert_areas "the upgrade check's seed and read-back mark the backend changed" 'backend=true' \
  pull_request src/Anichron.UI/upgrade/seed.ts
assert_areas 'a UI path that only starts like the upgrade folder is the UI' 'backend=false' \
  pull_request src/Anichron.UI/upgrade-notes/a.ts
for path in package.json pnpm-lock.yaml pnpm-workspace.yaml .nvmrc tsconfig.json tsconfig.e2e.json \
  'patches/@stryker-mutator__vitest-runner@10.1.1.patch'; do
  assert_areas "$path, which the upgrade check's read-back installs or runs with, marks the backend changed" 'backend=true' \
    pull_request "src/Anichron.UI/$path"
done
assert_areas 'a package.json deeper in the UI is the UI' 'backend=false' \
  pull_request src/Anichron.UI/src/package.json
assert_areas "the E2E library, which the upgrade check takes from the release, is the UI" 'backend=false' \
  pull_request src/Anichron.UI/e2e/media/mira/lighthouse.jpg
linked=$(sed -n 's|.*Include="\.\./\(Anichron\.UI/[^"]*\)".*|src/\1|p' "$here"/../src/*/*.csproj)
assert_contains 'a backend project links the StrykerJS fixtures' 'src/Anichron.UI/stryker/killer-first.fixture.json' "$linked"
while read -r path; do
  assert_areas "$path, which a backend project links, marks the backend changed" 'backend=true' pull_request "$path"
done <<<"$linked"
assert_areas "a StrykerJS test beside the fixtures is the UI" 'backend=false' \
  pull_request src/Anichron.UI/stryker/killer-first.test.ts src/Anichron.UI/stryker/fixtures/kills.fixture.ts
assert_areas "the self-hosting doc, whose commands the upgrade check runs, marks the backend changed" 'backend=true' \
  pull_request docs/self-hosting.md
assert_areas 'another doc beside it is still only docs' 'backend=false' \
  pull_request docs/self-hosting-notes.md
assert_areas 'a path that only starts like the UI folder is not the UI' 'backend=true' \
  pull_request src/Anichron.UI.Tests/Example.cs
assert_areas 'a rename out of the UI lists its new path and marks the backend changed' 'backend=true' \
  pull_request src/Anichron.UI/scripts/check.sh scripts/check.sh
assert_areas 'deleting a UI file leaves the backend unchanged' 'backend=false' \
  pull_request src/Anichron.UI/src/features/placeholder/PlaceholderPage.tsx
assert_areas 'deleting a backend file marks the backend changed' 'backend=true' \
  pull_request src/Anichron.Worker/Crawling/Removed.cs
assert_areas 'a quoted path git could not print plainly marks the backend changed' 'backend=true' \
  pull_request '"src/Anichron.UI/caf\303\251.ts"'
assert_areas 'a pull request with no changed path marks the backend changed' 'backend=true' \
  pull_request
assert_areas 'markdown outside src leaves the backend unchanged' 'backend=false' \
  pull_request CLAUDE.md docs/architecture/ui-design-system.md docs/adr/0014-ui-mutation-scope-excludes-views.md
assert_areas 'markdown next to a UI change leaves the backend unchanged' 'backend=false' \
  pull_request src/Anichron.UI/index.html README.md
assert_areas 'ADR 0005, which the mutation guard reads, marks the backend changed' 'backend=true' \
  pull_request docs/adr/0005-mutation-scope-excludes-unkillable-and-wiring-code.md
assert_areas 'the triage labels, which state-labels.sh parses, mark the backend changed' 'backend=true' \
  pull_request docs/agents/triage-labels.md
assert_areas 'another agents doc leaves the backend unchanged' 'backend=false' \
  pull_request docs/agents/issue-tracker.md
assert_areas 'markdown under src marks the backend changed' 'backend=true' \
  pull_request src/Anichron.API/Notes.md
assert_areas 'a docs file that is not markdown marks the backend changed' 'backend=true' \
  pull_request docs/schema.sql
assert_areas 'a path that only ends like markdown is not markdown' 'backend=true' \
  pull_request docs/notes.md.sh
assert_areas 'the hands-on checks next to a UI change leave the backend unchanged' 'backend=false' \
  pull_request src/Anichron.UI/src/app/router.tsx tools/hands-on/checks.json
assert_areas 'another tool marks the backend changed' 'backend=true' \
  pull_request tools/media/testbed.py
assert_areas 'a path that only starts like the hands-on folder is not it' 'backend=true' \
  pull_request tools/hands-on-old/checks.json

echo "other events"

assert_areas 'a push marks the backend changed whatever its paths' 'backend=true' \
  push src/Anichron.UI/index.html
mapfile -t many < <(seq -f 'src/Anichron.UI/src/%06g.ts' 20000)
assert_areas 'a push reads its whole list, so the command that writes it never fails' 'backend=true' \
  push "${many[@]}"
assert_areas 'a manual run marks the backend changed' 'backend=true' \
  workflow_dispatch

echo "misconfiguration"

out=$("$script" 2>&1 </dev/null); status=$?
if [ "$status" -eq 2 ] && [[ "$out" == *usage* ]]; then pass 'a missing event name is refused'; else fail 'a missing event name is refused' 'exit 2 with usage' "exit $status with: $out"; fi

finish_tests
