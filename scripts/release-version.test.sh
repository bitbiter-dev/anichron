#!/usr/bin/env bash
# Tests for release-version.sh. Run: scripts/verify.sh script-tests scripts/release-version.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/release-version.sh"

echo 'release-version'

assert_output 'a stable tag is its version' 0 '1.2.3' "$script" v1.2.3
assert_output 'a pre-release tag is its version' 0 '1.0.0-beta.2' "$script" v1.0.0-beta.2
for tag in v1.0 1.0.0 v1.0.0-beta v01.0.0 v1.0.0-beta.0 v1.0.0-Beta.1 v1.0.0.1; do
  assert_output "the tag $tag is refused" 1 "$tag is not vX.Y.Z or vX.Y.Z-LABEL.N" "$script" "$tag"
done
assert_exit 'no tag is a usage error' 2 'usage:' "$script"
assert_exit 'two tags are a usage error' 2 'usage:' "$script" v1.0.0 v1.0.1

finish_tests
