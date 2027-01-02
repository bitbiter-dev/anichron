#!/usr/bin/env bash
# Tests for release.sh. Run: scripts/verify.sh script-tests scripts/release.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
work=$(cd "$(mktemp -d "${TMPDIR:-/tmp}/release-test.XXXXXXXX")" && pwd)
trap 'rm -rf "$work"' EXIT
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1

checkout="$work/checkout"
script="$checkout/scripts/release.sh"
signer="$here/fixtures/fake-security-key/ssh-keygen"

bin="$work/bin"
state="$work/state"
mkdir -p "$bin"

cat >"$bin/docker" <<'EOF'
#!/usr/bin/env bash
key() { printf '%s' "$1" | tr '/:@' '___'; }
[ "$1 $2" = 'buildx imagetools' ] || exit 9
case "$3" in
  inspect)
    file="$FAKE_STATE/images/$(key "$4")"
    [ ! -e "$file.unreadable" ] || { echo 'ERROR: unauthorized: incorrect username or password' >&2; exit 1; }
    [ -f "$file" ] || { echo "ERROR: $4: not found" >&2; exit 1; }
    printf '{"mediaType":"application/vnd.oci.image.index.v1+json","digest":"%s","size":855}\n' "$(cat "$file")" ;;
  create)
    [ "$4" = -t ] || exit 9
    echo "create $5 $6" >>"$FAKE_STATE/creates"
    digest="${6#*@}"
    [ ! -e "$FAKE_STATE/create-lands-elsewhere" ] || digest=sha256:elsewhere
    echo "$digest" >"$FAKE_STATE/images/$(key "$5")" ;;
  *) exit 9 ;;
esac
EOF

cat >"$bin/gh" <<'EOF'
#!/usr/bin/env bash
case "$1 $2" in
  'api repos/{owner}/{repo}/commits/'*) cat "$FAKE_STATE/commit" ;;
  "api repos/{owner}/{repo}/compare/$(cat "$FAKE_STATE/commit")...master") cat "$FAKE_STATE/compare" ;;
  'release view') [ -e "$FAKE_STATE/release" ] ;;
  'release create') echo "gh $*" >>"$FAKE_STATE/releases"; touch "$FAKE_STATE/release" ;;
  *) exit 9 ;;
esac
EOF
chmod +x "$bin/docker" "$bin/gh"

cat >"$work/ci.yml" <<'EOF'
jobs:
  e2e:
    strategy:
      matrix:
        include:
          - repo: not-a-published-image
  docker-publish:
    steps:
      - uses: docker/metadata-action@v6
        id: meta
        env:
          DOCKER_METADATA_SHORT_SHA_LENGTH: 7
    strategy:
      matrix:
        include:
          - name: API
            repo: anichron-api
            dockerfile: src/Anichron.API/Dockerfile
          - name: Worker
            repo: anichron-worker
            dockerfile: src/Anichron.Worker/Dockerfile
  report:
    steps:
      - repo: not-published-either
EOF

mkdir -p "$work/keys"
"$signer" make ecdsa "$work/keys/touch-id"
"$signer" make ed25519 "$work/keys/hardware"
"$signer" make ed25519 "$work/keys/stranger"
ssh-keygen -q -t ed25519 -N '' -C '' -f "$work/keys/plain"

git_as_mira init --quiet --bare "$work/origin.git"
git_as_mira init --quiet "$checkout"
git -C "$checkout" remote add origin "$work/origin.git"
git_as_mira -C "$checkout" commit --quiet --allow-empty -m 'chore: Start'
commit=$(git -C "$checkout" rev-parse HEAD)
short="${commit:0:7}"
mkdir -p "$checkout/scripts" "$checkout/.github"
cp "$here"/{release,release-images,release-signature,release-version,published-images,image-digest}.sh "$checkout/scripts"
signers="$checkout/.github/release-signers"

accepts() { printf '%s namespaces="git" %s\n' "$1" "$(cat "$work/keys/$1.pub")"; }

# sign <tag> [key] [name the signature is for]: origin has <tag>, signed by [key].
sign() {
  local name="${3:-$1}"
  git_as_mira -C "$checkout" -c gpg.format=ssh -c gpg.ssh.program="$signer" -c user.signingkey="$work/keys/${2:-hardware}" \
    tag --force --sign -m "$name" "$name" "$commit" >/dev/null
  push "$1" "$(git -C "$checkout" rev-parse "refs/tags/$name")"
}

# push <tag> <object>: origin has <tag> on <object>, and the checkout has no tag.
push() {
  git -C "$checkout" push --quiet --force origin "$2:refs/tags/$1"
  git -C "$checkout" tag --list | xargs git -C "$checkout" tag --delete >/dev/null
}

# fresh [tag]: master's run published both sha- images, origin has [tag] signed
# (default v1.0.0), and nothing else exists.
fresh() {
  { accepts touch-id; accepts hardware; } >"$signers"
  sign "${1:-v1.0.0}"
  rm -rf "$state"
  mkdir -p "$state/images"
  echo "$commit" >"$state/commit"
  echo ahead >"$state/compare"
  echo sha256:api >"$state/images/mira_anichron-api_sha-$short"
  echo sha256:worker >"$state/images/mira_anichron-worker_sha-$short"
}

namespace=mira
run() { DOCKERHUB_USERNAME="$namespace" FAKE_STATE="$state" PATH="$bin:$PATH" "$script" "$1" "${2:-$work/ci.yml}" 2>&1; }

creates() { sort "$state/creates" 2>/dev/null; }
releases() { cat "$state/releases" 2>/dev/null; }

# promotes <label> <tag> <release-create-line> <expected-create-lines...>
promotes() {
  local label="$1" tag="$2" release="$3" out status want
  shift 3
  fresh "$tag"
  out=$(run "$tag"); status=$?
  want=$(printf '%s\n' "$@" | sort)
  assert_ran "$label: exits 0" 0 '' "$status" "$out"
  assert_eq "$label: tags exactly these" "$want" "$(creates)"
  assert_eq "$label: opens a draft release" "$release" "$(releases)"
  assert_lacks "$label: never edge" ':edge ' "$(creates)"
  assert_lacks "$label: never a sha- tag" ':sha-' "$(cut -d' ' -f2 <<<"$(creates)")"
}

echo 'release.sh'

promotes 'an alpha pre-release' v1.0.0-alpha.1 \
  'gh release create v1.0.0-alpha.1 --verify-tag --draft --generate-notes --prerelease' \
  'create mira/anichron-api:1.0.0-alpha.1 mira/anichron-api@sha256:api' \
  'create mira/anichron-worker:1.0.0-alpha.1 mira/anichron-worker@sha256:worker'

promotes 'a beta pre-release' v1.0.0-beta.2 \
  'gh release create v1.0.0-beta.2 --verify-tag --draft --generate-notes --prerelease' \
  'create mira/anichron-api:1.0.0-beta.2 mira/anichron-api@sha256:api' \
  'create mira/anichron-worker:1.0.0-beta.2 mira/anichron-worker@sha256:worker'

promotes 'a stable release' v1.0.0 \
  'gh release create v1.0.0 --verify-tag --draft --generate-notes' \
  'create mira/anichron-api:1.0.0 mira/anichron-api@sha256:api' \
  'create mira/anichron-api:1.0 mira/anichron-api@sha256:api' \
  'create mira/anichron-api:1 mira/anichron-api@sha256:api' \
  'create mira/anichron-api:latest mira/anichron-api@sha256:api' \
  'create mira/anichron-worker:1.0.0 mira/anichron-worker@sha256:worker' \
  'create mira/anichron-worker:1.0 mira/anichron-worker@sha256:worker' \
  'create mira/anichron-worker:1 mira/anichron-worker@sha256:worker' \
  'create mira/anichron-worker:latest mira/anichron-worker@sha256:worker'

promotes 'a patch release' v1.0.1 \
  'gh release create v1.0.1 --verify-tag --draft --generate-notes' \
  'create mira/anichron-api:1.0.1 mira/anichron-api@sha256:api' \
  'create mira/anichron-api:1.0 mira/anichron-api@sha256:api' \
  'create mira/anichron-api:1 mira/anichron-api@sha256:api' \
  'create mira/anichron-api:latest mira/anichron-api@sha256:api' \
  'create mira/anichron-worker:1.0.1 mira/anichron-worker@sha256:worker' \
  'create mira/anichron-worker:1.0 mira/anichron-worker@sha256:worker' \
  'create mira/anichron-worker:1 mira/anichron-worker@sha256:worker' \
  'create mira/anichron-worker:latest mira/anichron-worker@sha256:worker'

fresh v1.0.0-alpha.1
echo identical >"$state/compare"
out=$(run v1.0.0-alpha.1); status=$?
assert_ran 'master itself is on master' 0 '' "$status" "$out"

# refuses <label> <tag> <needle> [workflow]: exit 1 with <needle>, nothing
# tagged, no release. Leaves the output in $out.
refuses() {
  local status
  out=$(run "$2" "${4:-}"); status=$?
  assert_ran "$1" 1 "$3" "$status" "$out"
  assert_eq "$1: tags nothing" '' "$(creates)"
  assert_eq "$1: opens no release" '' "$(releases)"
}

for tag in v1.0 1.0.0 v1.0.0-beta v01.0.0 v1.0.0-beta.0 v1.0.0-Beta.1 v1.0.0.1; do
  fresh
  refuses "the tag $tag is refused" "$tag" 'not vX.Y.Z or vX.Y.Z-LABEL.N'
done

for key in touch-id hardware; do
  fresh
  sign v1.0.0 "$key"
  out=$(run v1.0.0); status=$?
  assert_ran "a tag the $key key signed is promoted" 0 'mira/anichron-api:1.0.0 is sha256:api' "$status" "$out"
done

fresh
push v1.0.0 "$commit"
refuses 'a tag that is only a name for its commit is refused' v1.0.0 'v1.0.0 is not an annotated tag'

fresh
git_as_mira -C "$checkout" tag --annotate -m v1.0.0 v1.0.0 "$commit"
push v1.0.0 "$(git -C "$checkout" rev-parse refs/tags/v1.0.0)"
refuses 'an annotated tag nobody signed is refused' v1.0.0 'v1.0.0 does not carry exactly one SSH signature'

fresh
sign v1.0.0 stranger
refuses "another security key's tag is refused" v1.0.0 'no key in .github/release-signers signed v1.0.0'

fresh
for key in touch-id hardware; do
  FAKE_SK_FLAGS=00 sign v1.0.0 "$key"
  refuses "a tag the $key key signed without a touch is refused" v1.0.0 'v1.0.0 was signed without a touch'
done
FAKE_SK_FLAGS=04 sign v1.0.0
refuses 'a tag whose signature has only another flag is refused' v1.0.0 'v1.0.0 was signed without a touch'
FAKE_SK_FLAGS=05 sign v1.0.0
out=$(run v1.0.0); status=$?
assert_ran 'a touch beside another flag is a touch' 0 'mira/anichron-api:1.0.0 is sha256:api' "$status" "$out"

fresh
FAKE_SK_TYPE=webauthn-sk-ecdsa-sha2-nistp256@openssh.com sign v1.0.0 touch-id
refuses 'a WebAuthn signature, whose flags are elsewhere, is refused' v1.0.0 'v1.0.0 carries a WebAuthn signature'

fresh
sign v1.0.0 hardware v1.0.0-alpha.1
refuses 'a signed tag pushed under another name is refused' v1.0.0 'v1.0.0 was signed as v1.0.0-alpha.1'

fresh
{ cat "$signers"; accepts plain | sed 's/^plain/hardware/'; } >"$signers.new"
mv "$signers.new" "$signers"
refuses 'a key file with a key that asks for no touch is refused' v1.0.0 "is not a security key's"

fresh
sed -i.bak 's/namespaces="git" //' "$signers"
refuses 'a key file whose keys sign anything is refused' v1.0.0 "is not a security key's"

fresh
echo '# no key yet' >"$signers"
refuses 'a key file with no key is refused' v1.0.0 'holds no key'

fresh
rm "$signers"
refuses 'a checkout without a key file is refused' v1.0.0 'there is no .github/release-signers'

fresh
git_as_mira -C "$checkout" commit --quiet --allow-empty -m 'chore: Another'
other=$(git -C "$checkout" rev-parse HEAD)
echo "$other" >"$state/commit"
refuses "a commit GitHub gives that is not the signed one is refused" v1.0.0 "v1.0.0 was signed on $commit, but GitHub gives $other"

fresh
git -C "$checkout" push --quiet --delete origin v1.0.0
refuses 'a tag origin does not have is refused' v1.0.0 'cannot fetch v1.0.0'

assert_exit 'the signature check without a tag is a usage error' 2 'usage' "$checkout/scripts/release-signature.sh"
assert_exit 'the signature check of a tag that is not there fails' 1 'there is no tag v9.0.0' "$checkout/scripts/release-signature.sh" v9.0.0
out=$(ANICHRON_COLOR=1 "$checkout/scripts/release-signature.sh" v9.0.0 2>&1)
assert_eq 'asked to, it colours the reason' $'\033[31mrelease-signature: there is no tag v9.0.0\033[0m' "$out"

for compare in behind diverged; do
  fresh
  echo "$compare" >"$state/compare"
  refuses "a commit $compare master is refused" v1.0.0 "$commit is not on master"
done

fresh
rm "$state/images/mira_anichron-api_sha-$short"
refuses 'a missing first image is refused' v1.0.0 "mira/anichron-api:sha-$short is not published"
assert_contains 'the message says to rerun once master has published' 'rerun this job once it has published' "$out"
assert_contains 'the message says to tag another commit if the run failed' 'tag a master commit whose publish succeeded' "$out"
assert_contains "docker's reason follows" 'not found' "$out"

fresh
rm "$state/images/mira_anichron-worker_sha-$short"
refuses 'a missing second image is refused before the first is tagged' v1.0.0 "mira/anichron-worker:sha-$short is not published"
assert_contains 'its message says to rerun once master has published' 'rerun this job once it has published' "$out"
assert_contains 'its message says to tag another commit if the run failed' 'tag a master commit whose publish succeeded' "$out"

fresh
touch "$state/images/mira_anichron-worker_sha-$short.unreadable"
refuses 'an image that cannot be read is refused' v1.0.0 "cannot tell whether mira/anichron-worker:sha-$short exists. docker: ERROR: unauthorized"

fresh
touch "$state/images/mira_anichron-worker_1.0.0.unreadable"
refuses 'an exact version that cannot be read is refused' v1.0.0 'cannot tell whether mira/anichron-worker:1.0.0 exists. docker: ERROR: unauthorized'

fresh v1.0.0-beta.1
echo sha256:older >"$state/images/mira_anichron-worker_1.0.0-beta.1"
refuses 'an exact version on another digest is refused' v1.0.0-beta.1 'mira/anichron-worker:1.0.0-beta.1 already points to sha256:older'

fresh
echo sha256:older >"$state/images/mira_anichron-api_latest"
echo sha256:older >"$state/images/mira_anichron-api_1"
out=$(run v1.0.0); status=$?
assert_ran 'the floating tags move' 0 '' "$status" "$out"
assert_contains 'latest moves to the new digest' 'create mira/anichron-api:latest mira/anichron-api@sha256:api' "$(creates)"

fresh v1.0.0-alpha.1
touch "$state/create-lands-elsewhere"
out=$(run v1.0.0-alpha.1); status=$?
assert_ran 'a tag that lands on another digest fails' 1 'mira/anichron-api:1.0.0-alpha.1 points to sha256:elsewhere, not sha256:api' "$status" "$out"
assert_eq 'it opens no release' '' "$(releases)"

fresh v1.0.0-alpha.1
run v1.0.0-alpha.1 >/dev/null
rm "$state/creates" "$state/releases"
out=$(run v1.0.0-alpha.1); status=$?
assert_ran 'a rerun after a full release passes' 0 'v1.0.0-alpha.1 already has a release' "$status" "$out"
assert_eq 'the rerun opens no second release' '' "$(releases)"

fresh
grep -v 'repo:' "$work/ci.yml" >"$work/no-repos.yml"
refuses 'a workflow with no published repositories is refused' v1.0.0 'no repo: entries' "$work/no-repos.yml"

fresh
grep -v 'SHORT_SHA_LENGTH' "$work/ci.yml" >"$work/no-length.yml"
refuses 'a workflow with no sha- length is refused' v1.0.0 'no DOCKER_METADATA_SHORT_SHA_LENGTH' "$work/no-length.yml"

fresh v1.0.0-alpha.1
sed 's/SHORT_SHA_LENGTH: 7/SHORT_SHA_LENGTH: 9/' "$work/ci.yml" >"$work/nine.yml"
echo sha256:api >"$state/images/mira_anichron-api_sha-${commit:0:9}"
echo sha256:worker >"$state/images/mira_anichron-worker_sha-${commit:0:9}"
rm "$state/images/mira_anichron-api_sha-$short"
out=$(run v1.0.0-alpha.1 "$work/nine.yml"); status=$?
assert_ran 'the sha- length comes from the workflow' 0 'mira/anichron-api:1.0.0-alpha.1 is sha256:api' "$status" "$out"

fresh
namespace=''
out=$(run v1.0.0); status=$?
namespace=mira
assert_ran 'no Docker Hub namespace is a usage error' 2 'DOCKERHUB_USERNAME' "$status" "$out"

fresh
images() { DOCKERHUB_USERNAME=mira FAKE_STATE="$state" PATH="$bin:$PATH" "$checkout/scripts/release-images.sh" "$@" 2>&1; }
out=$(images "$commit" "$work/ci.yml"); status=$?
assert_ran 'the images of a commit are listed' 0 '' "$status" "$out"
assert_eq 'each with its sha- tag and digest' \
  "$(printf '%s\t%s\t%s\n' mira/anichron-api "sha-$short" sha256:api mira/anichron-worker "sha-$short" sha256:worker)" "$out"
echo sha256:older >"$state/images/mira_anichron-api_1.0.0"
out=$(images "$commit" "$work/ci.yml"); status=$?
assert_ran 'without --version, no version is looked at' 0 'sha256:api' "$status" "$out"
cat >"$bin/gh-variable" <<'SH'
#!/bin/sh
[ "$*" = 'variable get DOCKERHUB_USERNAME' ] && [ -z "$GH_FAILS" ] && echo mira
SH
chmod +x "$bin/gh-variable"
mkdir -p "$work/variable"
ln -s "$bin/gh-variable" "$work/variable/gh"
out=$(DOCKERHUB_USERNAME='' GH_FAILS='' FAKE_STATE="$state" PATH="$work/variable:$bin:$PATH" "$checkout/scripts/release-images.sh" "$commit" "$work/ci.yml" 2>&1); status=$?
assert_ran 'without DOCKERHUB_USERNAME, the repository variable is read' 0 'sha256:api' "$status" "$out"
out=$(DOCKERHUB_USERNAME='' GH_FAILS=1 FAKE_STATE="$state" PATH="$work/variable:$bin:$PATH" "$checkout/scripts/release-images.sh" "$commit" "$work/ci.yml" 2>&1); status=$?
assert_ran 'and one that cannot be read is refused' 1 'cannot read the repository variable' "$status" "$out"
for arguments in '' '--version' '--version 1.0.0' 'a b c'; do
  read -ra words <<<"$arguments"
  out=$(images "${words[@]}"); status=$?
  assert_ran "release-images.sh '$arguments' is a usage error" 2 'usage' "$status" "$out"
done

assert_exit 'no tag is a usage error' 2 'usage' "$script"
assert_exit 'too many arguments is a usage error' 2 'usage' "$script" v1.0.0 a b

finish_tests
