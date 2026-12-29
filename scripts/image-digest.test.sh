#!/usr/bin/env bash
# Tests for image-digest.sh, with a fake docker. Run: scripts/verify.sh script-tests scripts/image-digest.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/image-digest.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/image-digest-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/bin"

# docker inspects mira/api:1.0.0 as $work/inspect, or fails with $work/inspect-error.
cat >"$work/bin/docker" <<FAKE
#!/usr/bin/env bash
[ "\$*" = 'buildx imagetools inspect mira/api:1.0.0 --format {{json .Manifest}}' ] || { echo "unexpected docker \$*" >&2; exit 9; }
cat "$work/inspect" 2>/dev/null || { cat "$work/inspect-error" >&2; exit 1; }
FAKE
chmod +x "$work/bin/docker"
export PATH="$work/bin:$PATH"

echo 'image-digest.sh'

echo '{"digest":"sha256:first"}' >"$work/inspect"
assert_output 'a published tag prints its digest' 0 'sha256:first' "$script" mira/api:1.0.0

echo '{}' >"$work/inspect"
assert_exit 'an answer without a digest cannot be told' 1 'cannot tell whether mira/api:1.0.0 exists' "$script" mira/api:1.0.0

rm "$work/inspect"
echo 'ERROR: docker.io/mira/api:1.0.0: not found' >"$work/inspect-error"
assert_output 'a tag that is not there is not published' 3 \
  'mira/api:1.0.0 is not published. docker: ERROR: docker.io/mira/api:1.0.0: not found' "$script" mira/api:1.0.0

for reason in 'ERROR: unauthorized: incorrect username or password' 'bash: docker: command not found'; do
  echo "$reason" >"$work/inspect-error"
  assert_output "'$reason' cannot be told" 1 "cannot tell whether mira/api:1.0.0 exists. docker: $reason" "$script" mira/api:1.0.0
done

assert_exit 'no argument is a usage error' 2 'usage:' "$script"

finish_tests
