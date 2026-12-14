#!/usr/bin/env bash
# Usage: scripts/readme-screenshots.sh
#
# Regenerates the README's screenshots, docs/images/readme/{home,story,settings}-{light,dark}.png:
#   1. builds the API and Worker images from this checkout (anichron-api:readme,
#      anichron-worker:readme) and the generator image (tools/media/Dockerfile);
#   2. copies the showcase photos (tools/media/showcase/) into a temporary
#      library, dated around today (UTC) in past years (tools/media/showcase.py);
#   3. starts the E2E stack (src/docker-compose.e2e.yml) on that library as the
#      compose project anichron-readme on https://localhost:$README_PORT
#      (default 8453), so a running E2E stack is left alone;
#   4. signs in as mira and captures each screen on the iPhone 16's full screen in
#      light and dark (src/Anichron.UI/e2e/readme/, playwright.readme.config.ts);
#   5. tears the stack down and deletes the library, also on failure;
#   6. refreshes the browser table's versions (scripts/browser-support.sh).
# Run it in a PR that changes what a screenshot shows, and commit the images.
#
# Exit: 0 written; 1 a step failed; 2 usage.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
media="$root/tools/media"
shots="$root/docs/images/readme"
port="${README_PORT:-8453}"

[ "$#" -eq 0 ] || { sed -n '2,18p' "$0" | sed 's/^# \{0,1\}//' >&2; exit 2; }

say() { printf 'readme-screenshots: %s\n' "$*"; }

export COMPOSE_PROJECT_NAME=anichron-readme
export E2E_API_IMAGE=anichron-api:readme E2E_WORKER_IMAGE=anichron-worker:readme E2E_PORT="$port"
compose() { docker compose -f "$root/src/docker-compose.e2e.yml" "$@"; }

work="$(mktemp -d "${TMPDIR:-/tmp}/readme-screenshots.XXXXXXXX")"
export E2E_LIBRARY="$work/mira"
stop() {
  compose down --volumes --remove-orphans >/dev/null 2>&1 || true
  rm -rf "$work"
}
trap stop EXIT

say 'building the images'
docker build --quiet -f "$root/src/Anichron.API/Dockerfile" -t "$E2E_API_IMAGE" "$root/src" >/dev/null
docker build --quiet -f "$root/src/Anichron.Worker/Dockerfile" -t "$E2E_WORKER_IMAGE" "$root/src" >/dev/null
docker build --quiet -t anichron-media "$media" >/dev/null

say 'dating the showcase library'
docker run --rm --user "$(id -u):$(id -g)" -v "$media:/tools:ro" -v "$work:/work" anichron-media \
  python /tools/showcase.py /tools/showcase /work/mira "$(date -u +%F)"

say "starting the stack on https://localhost:$port"
compose up --detach --wait --quiet-pull

say 'capturing'
mkdir -p "$shots"
E2E_BASE_URL="https://localhost:$port" README_SHOTS="$shots" \
  pnpm --dir "$root/src/Anichron.UI" exec playwright test --config playwright.readme.config.ts

"$root/scripts/browser-support.sh"
say "wrote $shots and the browser table; review and commit them"
