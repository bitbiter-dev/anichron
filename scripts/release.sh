#!/usr/bin/env bash
# Usage: scripts/release.sh <tag> [workflow]
#
# Promotes the images master's CI published for the commit <tag> points to,
# then opens a draft GitHub release for it (docs/releasing.md, ADR 0030). The
# release workflow (.github/workflows/release.yml) runs it with the pushed tag.
#   1. <tag> is a release tag (scripts/release-version.sh), and its commit is on
#      master.
#   2. The maintainer signed <tag> (scripts/release-signature.sh), on that commit.
#   3. Every repository in <workflow>'s docker-publish matrix (default:
#      .github/workflows/ci.yml) has $DOCKERHUB_USERNAME/<repo>:sha-<hash>,
#      the hash cut to the meta step's DOCKER_METADATA_SHORT_SHA_LENGTH.
#   4. No exact version tag already points to another digest, or can't be read
#      for a reason other than not being there.
#   5. Each image's digest gets the exact version; a stable release also gets
#      X.Y, X and latest. Nothing is built, and edge and sha- are never written.
#   6. A draft release with generated notes, a pre-release for LABEL.N, unless
#      the tag already has one.
# Every check runs before anything is tagged, so a rerun is safe. Needs `gh`
# authenticated (GH_TOKEN), `docker` signed in to Docker Hub, buildx, jq, yq and
# this checkout's origin.
#
# Exit 0: promoted, and the release exists. Exit 1: a check or step failed,
# the reason on stderr. Exit 2: usage.
set -euo pipefail

usage() {
  echo 'usage: release.sh <tag> [workflow]' >&2
  exit 2
}
[ "$#" -ge 1 ] && [ "$#" -le 2 ] || usage
tag="$1"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
workflow="${2:-$root/.github/workflows/ci.yml}"
namespace="${DOCKERHUB_USERNAME:-}"
[ -n "$namespace" ] || { echo 'release: DOCKERHUB_USERNAME (the Docker Hub namespace) is not set' >&2; exit 2; }

say() { printf 'release: %s\n' "$*" >&2; }
die() { say "$*"; exit 1; }

version=$("$(dirname "${BASH_SOURCE[0]}")/release-version.sh" "$tag" 2>&1) || die "$version"
if [[ "$version" == *-* ]]; then
  prerelease=true
  tags=("$version")
else
  prerelease=false
  IFS=. read -r major minor _ <<<"$version"
  tags=("$version" "$major.$minor" "$major" latest)
fi

commit=$(gh api "repos/{owner}/{repo}/commits/$tag" --jq .sha) || die "cannot resolve the commit of $tag"
status=$(gh api "repos/{owner}/{repo}/compare/$commit...master" --jq .status) \
  || die "cannot compare $commit with master"
case "$status" in
  ahead|identical) ;;
  *) die "$commit is not on master (compare: $status)" ;;
esac

git -C "$root" fetch --quiet --force --no-tags origin "refs/tags/$tag:refs/tags/$tag" || die "cannot fetch $tag"
"$root/scripts/release-signature.sh" "$tag" || die "$tag is refused, and nothing was promoted"
signed=$(git -C "$root" rev-parse --verify --quiet "refs/tags/$tag^{commit}") || die "cannot read the commit $tag was signed on"
[ "$signed" = "$commit" ] || die "$tag was signed on $signed, but GitHub gives $commit"

publish='.jobs."docker-publish"'
length=$(yq "$publish.steps[] | select(.id == \"meta\") | .[\"env\"].DOCKER_METADATA_SHORT_SHA_LENGTH" "$workflow")
[[ "$length" =~ ^[1-9][0-9]*$ ]] \
  || die "no DOCKER_METADATA_SHORT_SHA_LENGTH on the meta step of $workflow's docker-publish job"
short="${commit:0:length}"
images=$("$(dirname "${BASH_SOURCE[0]}")/published-images.sh" "$workflow") || die "cannot tell which images $workflow publishes"
mapfile -t repos < <(cut -f1 <<<"$images")

digest_of() { docker buildx imagetools inspect "$1" --format '{{json .Manifest}}' | jq -er .digest; }

errors=$(mktemp)
trap 'rm -f "$errors"' EXIT
declare -A digests=()
for repo in "${repos[@]}"; do
  source_ref="$namespace/$repo:sha-$short"
  digest=$(digest_of "$source_ref" 2>"$errors") \
    || die "$source_ref is not published. If master's run for $commit is still going, rerun this job once it has published. If that run was cancelled or failed, tag a master commit whose publish succeeded. docker: $(cat "$errors")"
  digests[$repo]="$digest"
  if existing=$(digest_of "$namespace/$repo:$version" 2>"$errors"); then
    [ "$existing" = "$digest" ] \
      || die "$namespace/$repo:$version already points to $existing, not $digest: an exact version never moves"
  elif ! grep -q 'not found' "$errors"; then
    die "cannot tell whether $namespace/$repo:$version exists. docker: $(cat "$errors")"
  fi
done

for repo in "${repos[@]}"; do
  digest="${digests[$repo]}"
  for tag_name in "${tags[@]}"; do
    target="$namespace/$repo:$tag_name"
    docker buildx imagetools create -t "$target" "$namespace/$repo@$digest" >&2 || die "cannot tag $target"
    landed=$(digest_of "$target") || die "cannot read $target back"
    [ "$landed" = "$digest" ] || die "$target points to $landed, not $digest"
    say "$target is $digest"
  done
done

if gh release view "$tag" >/dev/null 2>&1; then
  say "$tag already has a release"
  exit 0
fi
args=(--verify-tag --draft --generate-notes)
if [ "$prerelease" = true ]; then args+=(--prerelease); fi
gh release create "$tag" "${args[@]}" >&2 || die "cannot create the release for $tag"
say "opened a draft release for $tag; add the upgrade note if needed, then publish it"
