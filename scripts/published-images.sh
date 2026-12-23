#!/usr/bin/env bash
# Usage: scripts/published-images.sh [workflow]
#
# Lists the images CI publishes, from the docker-publish matrix of <workflow>
# (default: this checkout's .github/workflows/ci.yml): one line per image, its
# Docker Hub repository and its Dockerfile's path from the repository root,
# separated by a tab. Needs yq.
#
# Exit: 0 listed; 1 the matrix names no repository, or yq failed; 2 usage.
set -euo pipefail

[ "$#" -le 1 ] || { echo 'usage: scripts/published-images.sh [workflow]' >&2; exit 2; }
workflow="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/.github/workflows/ci.yml}"

images=$(yq '.jobs."docker-publish".strategy.matrix.include[] | select(.repo != null) | [.repo, .dockerfile] | @tsv' "$workflow") || exit 1
if [ -z "$images" ]; then
  echo "no repo: entries in $workflow's docker-publish job" >&2
  exit 1
fi
printf '%s\n' "$images"
