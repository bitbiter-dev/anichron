#!/usr/bin/env bash
# Tests for keep-published.sh, with a fake docker. Run: scripts/verify.sh script-tests scripts/keep-published.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/keep-published.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/keep-published-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/bin"

# docker inspects $work/inspect, or fails with $work/inspect-error, and logs each tag it creates to $work/creates.
cat >"$work/bin/docker" <<FAKE
#!/usr/bin/env bash
case "\$1 \$2 \$3" in
  'buildx imagetools inspect')
    [ "\$4" = mira/api:sha-1234567 ] || { echo "unexpected inspect \$4" >&2; exit 9; }
    cat "$work/inspect" 2>/dev/null || { cat "$work/inspect-error" >&2; exit 1; } ;;
  'buildx imagetools create')
    [ ! -e "$work/create-fails" ] || { echo 'ERROR: denied' >&2; exit 1; }
    echo "\${*:4}" >>"$work/creates" ;;
  *) echo "unexpected docker \$*" >&2; exit 9 ;;
esac
FAKE
chmod +x "$work/bin/docker"

# run <args...>: sets out (stdout), errors, status and creates.
run() {
  : >"$work/creates"
  out=$(PATH="$work/bin:$PATH" "$script" "$@" 2>"$work/errors"); status=$?
  errors=$(cat "$work/errors") creates=$(cat "$work/creates")
}

echo 'keep-published.sh'

tags=$'mira/api:sha-1234567\nmira/api:edge'

echo 'ERROR: docker.io/mira/api:sha-1234567: not found' >"$work/inspect-error"
run "$tags"
assert_eq 'an image not published yet is to be built' '0 kept=false' "$status $out"
assert_eq 'and no tag moves' '' "$creates"

echo '{"digest":"sha256:first"}' >"$work/inspect"
run "$tags"
assert_eq 'a published image is kept' '0 kept=true' "$status $out"
assert_eq 'and only the other tag is pointed at it' '-t mira/api:edge mira/api@sha256:first' "$creates"

run 'mira/api:sha-1234567'
assert_eq 'a published image without another tag is kept' '0 kept=true' "$status $out"
assert_eq 'and nothing is tagged' '' "$creates"

touch "$work/create-fails"
run "$tags"
assert_ran 'a tag that cannot be moved fails' 1 'cannot tag mira/api:edge' "$status" "$errors"
assert_eq 'and prints no answer' '' "$out"
rm "$work/create-fails"

echo '{}' >"$work/inspect"
run "$tags"
assert_ran 'an answer without a digest fails' 1 'cannot tell whether mira/api:sha-1234567 exists' "$status" "$errors"

rm "$work/inspect"
echo 'ERROR: unauthorized: incorrect username or password' >"$work/inspect-error"
run "$tags"
assert_ran 'a registry that cannot tell fails' 1 'docker: ERROR: unauthorized' "$status" "$errors"
assert_eq 'and prints no answer' '' "$out"

run 'mira/api:edge'
assert_ran 'tags without a sha- one fail' 1 'not exactly one sha- tag' "$status" "$errors"
run $'mira/api:sha-1234567\nmira/api:sha-7654321'
assert_ran 'tags with two sha- ones fail' 1 'not exactly one sha- tag' "$status" "$errors"
run
assert_ran 'no argument is a usage error' 2 'usage:' "$status" "$errors"

finish_tests
