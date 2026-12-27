#!/usr/bin/env bash
# Usage: scripts/image-digest.sh <image tag>
#
# Prints the digest a published image's tag points to. Tells a tag that isn't
# published from a registry that can't say. Needs docker with buildx, and jq.
#
# Exit: 0 printed; 3 the tag isn't published; 1 it can't be told; 2 usage.
# Docker's reason is on stderr.
set -euo pipefail

[ "$#" -eq 1 ] || { echo 'usage: scripts/image-digest.sh <image tag>' >&2; exit 2; }

errors=$(mktemp)
trap 'rm -f "$errors"' EXIT
if docker buildx imagetools inspect "$1" --format '{{json .Manifest}}' 2>"$errors" | jq -er .digest 2>>"$errors"; then
  exit 0
fi
if grep -q ': not found' "$errors"; then
  echo "$1 is not published. docker: $(cat "$errors")" >&2
  exit 3
fi
echo "cannot tell whether $1 exists. docker: $(cat "$errors")" >&2
exit 1
