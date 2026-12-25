#!/usr/bin/env bash
# Usage: scripts/release-signature.sh <tag>
#
# Checks that the maintainer signed the release tag <tag> of this checkout with
# a key that asks for a touch (ADR 0030). scripts/release.sh runs it before it
# promotes anything, and the release wizard before it pushes the tag.
#   1. Every line of .github/release-signers is a security key's (an sk- type),
#      for the principal touch-id or hardware, limited to git signatures.
#   2. <tag> is an annotated tag on a commit whose own tag line says <tag>, so a
#      signed tag cannot be pushed again under another name.
#   3. git verifies its one signature, an SSH one, against that file.
#   4. It is no WebAuthn signature, which ssh-keygen takes for an ecdsa key's and
#      which ends in other fields. The signature says the key saw its user: bit 0x01 of its flags, the fifth
#      byte from its end. ssh-keygen verifies a signature without it.
# Needs git, ssh-keygen and openssl. With ANICHRON_COLOR set, the reason is red.
#
# Exit: 0 signed; 1 not, the reason on stderr; 2 usage.
set -euo pipefail

[ "$#" -eq 1 ] || { echo 'usage: scripts/release-signature.sh <tag>' >&2; exit 2; }
tag="$1"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
signers="$root/.github/release-signers"

die() {
  if [ -n "${ANICHRON_COLOR:-}" ]; then printf '\033[31mrelease-signature: %s\033[0m\n' "$*" >&2; else printf 'release-signature: %s\n' "$*" >&2; fi
  exit 1
}

key='^(touch-id|hardware) namespaces="git" (sk-ssh-ed25519@openssh\.com|sk-ecdsa-sha2-nistp256@openssh\.com) [A-Za-z0-9+/]+=*( .*)?$'
[ -f "$signers" ] || die 'there is no .github/release-signers'
keys=0
while IFS= read -r line || [ -n "$line" ]; do
  case "$line" in ''|'#'*) continue ;; esac
  [[ "$line" =~ $key ]] || die "a line of .github/release-signers is not a security key's: $line"
  keys=$((keys + 1))
done <"$signers"
[ "$keys" -gt 0 ] || die '.github/release-signers holds no key'

ref="refs/tags/$tag"
type=$(git -C "$root" cat-file -t "$ref" 2>/dev/null) || die "there is no tag $tag"
[ "$type" = tag ] || die "$tag is not an annotated tag, so nobody signed it"
content=$(git -C "$root" cat-file tag "$ref")
headers="${content%%$'\n\n'*}"
[ "$(sed -n 's/^type //p' <<<"$headers")" = commit ] || die "$tag does not tag a commit"
name=$(sed -n 's/^tag //p' <<<"$headers")
[ "$name" = "$tag" ] || die "$tag was signed as $name"

[ "$(grep '^-----BEGIN ' <<<"$content")" = '-----BEGIN SSH SIGNATURE-----' ] || die "$tag does not carry exactly one SSH signature"
blob() {
  sed -n '/^-----BEGIN SSH SIGNATURE-----$/,/^-----END SSH SIGNATURE-----$/{/^-----/d;p;}' <<<"$content" | tr -d '\n' | openssl base64 -d -A
}
[ "$(blob | LC_ALL=C tr -cd '[:print:]' | grep -c 'webauthn-sk-')" -eq 0 ] || die "$tag carries a WebAuthn signature"
verified=$(git -C "$root" -c gpg.ssh.program=ssh-keygen -c gpg.ssh.allowedSignersFile="$signers" -c gpg.ssh.revocationFile= \
  verify-tag "$ref" 2>&1) || die "no key in .github/release-signers signed $tag: $verified"

flags=$(blob | tail -c 5 | head -c 1 | od -An -tu1 | tr -d ' ')
(((flags & 1) == 1)) || die "$tag was signed without a touch"
