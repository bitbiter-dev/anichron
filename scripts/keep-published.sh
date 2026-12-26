#!/usr/bin/env bash
# Usage: scripts/keep-published.sh <tags>
#
# Keeps ci.yml's docker-publish from pushing an image's sha- tag again
# (ADR 0030). <tags> is the metadata step's list, one full image tag per line,
# exactly one of them sha-<hash>. When that one is published, points the others
# at its digest and prints `kept=true`; when it isn't, changes nothing and
# prints `kept=false`. Needs docker with buildx, and jq.
#
# Exit: 0 printed; 1 no single sha- tag, the registry can't tell whether it is
# published, or a tag can't be moved, the reason on stderr; 2 usage.
set -euo pipefail

[ "$#" -eq 1 ] || { echo 'usage: scripts/keep-published.sh <tags>' >&2; exit 2; }
die() { printf '%s\n' "$*" >&2; exit 1; }

shas=() others=()
while IFS= read -r tag; do
  case "$tag" in
    '') ;;
    *:sha-*) shas+=("$tag") ;;
    *) others+=("$tag") ;;
  esac
done <<<"$1"
[ "${#shas[@]}" -eq 1 ] || die "not exactly one sha- tag in: $1"
published="${shas[0]}"

errors=$(mktemp)
trap 'rm -f "$errors"' EXIT
if ! digest=$(docker buildx imagetools inspect "$published" --format '{{json .Manifest}}' 2>"$errors" | jq -er .digest 2>>"$errors"); then
  grep -q 'not found' "$errors" || die "cannot tell whether $published exists. docker: $(cat "$errors")"
  echo 'kept=false'
  exit 0
fi
echo "$published is published already, so it stays: $digest" >&2
for tag in "${others[@]}"; do
  docker buildx imagetools create -t "$tag" "${published%:*}@$digest" >&2 || die "cannot tag $tag"
done
echo 'kept=true'
