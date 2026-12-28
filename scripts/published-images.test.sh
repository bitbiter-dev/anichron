#!/usr/bin/env bash
# Tests for published-images.sh. Run: scripts/verify.sh script-tests scripts/published-images.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/published-images.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

echo 'published-images'

cat >"$work/ci.yml" <<'YAML'
jobs:
  build:
    strategy: { matrix: { include: [{ repo: other, dockerfile: Other }] } }
  docker-publish:
    strategy:
      matrix:
        include:
          - name: API
            repo: mira-api
            dockerfile: src/Api/Dockerfile
          - name: Worker
            repo: mira-worker
            dockerfile: src/Worker/Dockerfile
YAML
assert_output 'lists each repository of the publish matrix with its Dockerfile' 0 \
  $'mira-api\tsrc/Api/Dockerfile\nmira-worker\tsrc/Worker/Dockerfile' "$script" "$work/ci.yml"

echo 'jobs: { docker-publish: { strategy: { matrix: { include: [] } } } }' >"$work/empty.yml"
assert_output 'a matrix with no repository fails' 1 "no repo: entries in $work/empty.yml's docker-publish job" "$script" "$work/empty.yml"
assert_exit 'a missing workflow fails' 1 'no such file' "$script" "$work/none.yml"
assert_exit 'two workflows are a usage error' 2 'usage:' "$script" a.yml b.yml

missing=$("$script" | cut -f2 | while read -r file; do [ -f "$here/../$file" ] || echo "$file"; done)
assert_eq "this checkout's Dockerfiles exist" '' "$missing"

finish_tests
