#!/usr/bin/env bash
# Usage: scripts/release-images.sh [--version <version>] <commit> [workflow]
#
# Finds the images a release of the full sha <commit> promotes: for every
# repository in <workflow>'s docker-publish matrix (default:
# .github/workflows/ci.yml), the namespace's <repo>:sha-<hash>, the hash cut
# to the meta step's DOCKER_METADATA_SHORT_SHA_LENGTH. Prints one line per
# image: its repository, its sha- tag and its digest, separated by tabs.
#
# With --version, the image's exact version tag must also be free, or already
# on that digest. One that can't be read, for a reason other than not being
# there, is not free.
#
# scripts/release.sh promotes what it prints; the release wizard offers and
# checks commits with it. The Docker Hub namespace is $DOCKERHUB_USERNAME, or
# else the repository variable of that name (gh). Needs docker with buildx, jq
# and yq.
#
# Exit: 0 printed; 1 an image is not published, its version is taken, or a tool
# failed, the reason on stderr; 2 usage.
set -euo pipefail

usage() {
  echo 'usage: scripts/release-images.sh [--version <version>] <commit> [workflow]' >&2
  exit 2
}
version=''
if [ "${1:-}" = --version ]; then
  [ "$#" -ge 2 ] || usage
  version="$2"
  shift 2
fi
[ "$#" -ge 1 ] && [ "$#" -le 2 ] || usage
commit="$1"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
workflow="${2:-$root/.github/workflows/ci.yml}"
namespace="${DOCKERHUB_USERNAME:-}"

die() { printf '%s\n' "$*" >&2; exit 1; }
[ -n "$namespace" ] || namespace=$(cd "$root" && gh variable get DOCKERHUB_USERNAME) || die 'cannot read the repository variable DOCKERHUB_USERNAME'

length=$(yq '.jobs."docker-publish".steps[] | select(.id == "meta") | .["env"].DOCKER_METADATA_SHORT_SHA_LENGTH' "$workflow")
[[ "$length" =~ ^[1-9][0-9]*$ ]] \
  || die "no DOCKER_METADATA_SHORT_SHA_LENGTH on the meta step of $workflow's docker-publish job"
tag="sha-${commit:0:length}"
images=$("$root/scripts/published-images.sh" "$workflow") || die "cannot tell which images $workflow publishes"
mapfile -t repos < <(cut -f1 <<<"$images")

errors=$(mktemp)
trap 'rm -f "$errors"' EXIT
digest_of() { docker buildx imagetools inspect "$1" --format '{{json .Manifest}}' 2>"$errors" | jq -er .digest 2>>"$errors"; }

found=()
for repo in "${repos[@]}"; do
  digest=$(digest_of "$namespace/$repo:$tag") || die "$namespace/$repo:$tag is not published. docker: $(cat "$errors")"
  found+=("$repo"$'\t'"$tag"$'\t'"$digest")
  [ -n "$version" ] || continue
  if existing=$(digest_of "$namespace/$repo:$version"); then
    [ "$existing" = "$digest" ] \
      || die "$namespace/$repo:$version already points to $existing, not $digest: an exact version never moves"
  elif ! grep -q 'not found' "$errors"; then
    die "cannot tell whether $namespace/$repo:$version exists. docker: $(cat "$errors")"
  fi
done
printf '%s\n' "${found[@]}"
