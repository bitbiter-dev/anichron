#!/usr/bin/env bash
# Usage: <changed paths, one per line> | scripts/changed-areas.sh <event-name>
#
# Prints `backend=true` or `backend=false`, for $GITHUB_OUTPUT. The backend is
# unchanged only on a pull request whose changed paths all lie under
# src/Anichron.UI/ or tools/hands-on/, or are Markdown outside src/, except what
# a backend job reads there:
#   - of src/Anichron.UI/, for scripts/upgrade-check.sh: upgrade/, the seed and
#     read-back, and what the read-back installs and runs with: package.json
#     (scripts/mutation-guard.sh reads it too), pnpm-lock.yaml,
#     pnpm-workspace.yaml, patches/, .nvmrc and tsconfig*.json;
#   - of src/Anichron.UI/, for the Tools tests: stryker/*.fixture.{json,txt},
#     linked by their csproj, and pnpm-lock.yaml again;
#   - ADR 0005, which scripts/mutation-guard.sh reads;
#   - docs/agents/triage-labels.md, which scripts/state-labels.sh parses;
#   - docs/self-hosting.md, whose commands scripts/upgrade-check.sh and
#     scripts/worker-user-check.sh run.
# The UI's sources in the API image are no exception: ci.yml's docker-api builds
# it on every pull request. Any other path, an empty list, and every other event
# count as a backend change, so an unclassified file can never skip a job.
set -euo pipefail

if [ "$#" -ne 1 ]; then
  echo 'usage: <changed paths> | changed-areas.sh <event-name>' >&2
  exit 2
fi

event="$1"
backend=true

if [ "$event" = pull_request ]; then
  paths=$(cat)
  if [ -n "$paths" ] && ! awk '
    /^src\/Anichron\.UI\/(upgrade|patches)\// { backend = 1; next }
    /^src\/Anichron\.UI\/(package\.json|pnpm-lock\.yaml|pnpm-workspace\.yaml|\.nvmrc|tsconfig[^\/]*\.json)$/ { backend = 1; next }
    /^src\/Anichron\.UI\/stryker\/[^\/]+\.fixture\.(json|txt)$/ { backend = 1; next }
    /^src\/Anichron\.UI\// { next }
    /^tools\/hands-on\// { next }
    /\.md$/ && !/^src\// && !/^docs\/adr\/0005-/ && !/^docs\/agents\/triage-labels\.md$/ && !/^docs\/self-hosting\.md$/ { next }
    { backend = 1 }
    END { exit !backend }' <<<"$paths"; then
    backend=false
  fi
fi

echo "backend=$backend"
