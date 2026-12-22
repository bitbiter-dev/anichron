#!/usr/bin/env bash
# Usage: scripts/release.sh <tag> [workflow]
#
# Promotes the images master's CI published for the commit <tag> points to,
# then opens a draft GitHub release for it (docs/releasing.md, ADR 0030). The
# release workflow (.github/workflows/release.yml) runs it with the pushed tag.
#   1. <tag> is vX.Y.Z or vX.Y.Z-LABEL.N, and its commit is on master.
#   2. Every repository in <workflow>'s docker-publish matrix (default:
#      .github/workflows/ci.yml) has $DOCKERHUB_USERNAME/<repo>:sha-<7 chars>.
#      The length is docker-publish's DOCKER_METADATA_SHORT_SHA_LENGTH.
#   3. No exact version tag already points to another digest.
#   4. Each image's digest gets the exact version; a stable release also gets
#      X.Y, X and latest. Nothing is built, and edge and sha- are never written.
#   5. A draft release with generated notes, a pre-release for LABEL.N, unless
#      the tag already has one.
# Every check runs before anything is tagged, so a rerun is safe. Needs `gh`
# authenticated (GH_TOKEN), `docker` signed in to Docker Hub, buildx and jq.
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
workflow="${2:-$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)/.github/workflows/ci.yml}"
namespace="${DOCKERHUB_USERNAME:-}"
[ -n "$namespace" ] || { echo 'release: DOCKERHUB_USERNAME (the Docker Hub namespace) is not set' >&2; exit 2; }

say() { printf 'release: %s\n' "$*" >&2; }
die() { say "$*"; exit 1; }

number='(0|[1-9][0-9]*)'
[[ "$tag" =~ ^v$number\.$number\.$number(-[a-z]+\.[1-9][0-9]*)?$ ]] \
  || die "$tag is not vX.Y.Z or vX.Y.Z-LABEL.N"
version="${tag#v}"
if [ -n "${BASH_REMATCH[4]}" ]; then
  prerelease=true
  tags=("$version")
else
  prerelease=false
  tags=("$version" "${BASH_REMATCH[1]}.${BASH_REMATCH[2]}" "${BASH_REMATCH[1]}" latest)
fi

commit=$(gh api "repos/{owner}/{repo}/commits/$tag" --jq .sha) || die "cannot resolve the commit of $tag"
status=$(gh api "repos/{owner}/{repo}/compare/$commit...master" --jq .status) \
  || die "cannot compare $commit with master"
case "$status" in
  ahead|identical) ;;
  *) die "$commit is not on master (master is $status of it)" ;;
esac
short="${commit:0:7}"

mapfile -t repos < <(awk '
  /^  [^ ]/ { inside = ($1 == "docker-publish:") }
  inside && $1 == "repo:" { print $2 }
  inside && $1 == "-" && $2 == "repo:" { print $3 }
' "$workflow")
[ "${#repos[@]}" -gt 0 ] || die "no repo: entries in $workflow's docker-publish job"

digest_of() { docker buildx imagetools inspect "$1" --format '{{json .Manifest}}' | jq -er .digest; }

errors=$(mktemp)
trap 'rm -f "$errors"' EXIT
declare -A digests=()
for repo in "${repos[@]}"; do
  source_ref="$namespace/$repo:sha-$short"
  digest=$(digest_of "$source_ref" 2>"$errors") \
    || die "$source_ref is not published. If master's run for $commit is still going, rerun this job once it has published. If that run was cancelled or failed, tag a master commit whose publish succeeded. docker: $(cat "$errors")"
  digests[$repo]="$digest"
  if existing=$(digest_of "$namespace/$repo:$version" 2>/dev/null) && [ "$existing" != "$digest" ]; then
    die "$namespace/$repo:$version already points to $existing, not $digest: an exact version never moves"
  fi
done

for repo in "${repos[@]}"; do
  digest="${digests[$repo]}"
  for t in "${tags[@]}"; do
    target="$namespace/$repo:$t"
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
! $prerelease || args+=(--prerelease)
gh release create "$tag" "${args[@]}" >&2 || die "cannot create the release for $tag"
say "opened a draft release for $tag; add the upgrade note if needed, then publish it"
