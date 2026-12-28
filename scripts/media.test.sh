#!/usr/bin/env bash
# Runs the media generator's Python tests, tools/media/test_*.py, inside the
# generator image (tools/media/Dockerfile), so it needs Docker and no host
# Python. Run: scripts/verify.sh script-tests scripts/media.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
media="$here/../tools/media"
image="anichron-media"

docker build --quiet --tag "$image" "$media" >/dev/null || { echo 'could not build the generator image' >&2; exit 1; }

args=("$@")
[ "${#args[@]}" -gt 0 ] || args=(discover --start-directory /tools --top-level-directory /tools)
docker run --rm --user "$(id -u):$(id -g)" --env PYTHONDONTWRITEBYTECODE=1 --env HOME=/tmp \
  -v "$media:/tools:ro" -w /tools "$image" python -m unittest "${args[@]}"
