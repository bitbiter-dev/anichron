#!/usr/bin/env bash
# Tests for first-sign-in.sh. Run: scripts/verify.sh script-tests scripts/first-sign-in.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/first-sign-in.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir "$work/bin"
state="$work/state"

# A fake docker prints the migration's log, and a fake curl is the API: each request's address, token and body
# is a line of $state/requests. It answers with the status in $state/<last part of the path>-status, its lines
# in turn, or else 200. A fake sleep records its pauses.
cat >"$work/bin/docker" <<'FAKE'
#!/usr/bin/env bash
echo "$*" >"$FAKE_STATE/docker"
[ -e "$FAKE_STATE/no-password" ] || echo "Temporary password for admin 'admin': made-up-words (sign in and change it)"
FAKE
cat >"$work/bin/curl" <<'FAKE'
#!/usr/bin/env bash
token='' url="${*: -1}" code=200
for word in "$@"; do
  case "$word" in 'Authorization: '*) token="${word#*: }" ;; esac
done
echo "$*" >>"$FAKE_STATE/arguments"
echo "$url|$token|$(jq -c .)" >>"$FAKE_STATE/requests"
codes="$FAKE_STATE/${url##*/}-status"
if [ -s "$codes" ]; then code=$(head -n 1 "$codes"); sed -i.bak 1d "$codes"; fi
[ "$code" != refused ] || { echo 'curl: refused' >&2; exit 7; }
printf '%s\n%s' '{"accessToken":"a-token"}' "$code"
FAKE
cat >"$work/bin/sleep" <<'FAKE'
#!/usr/bin/env bash
echo "$*" >>"$FAKE_STATE/sleeps"
FAKE
chmod +x "$work/bin"/*

fresh() { rm -rf "$state"; mkdir "$state"; }
run() { out=$(printf '%s\n' 'new "words" here' | FAKE_STATE="$state" PATH="$work/bin:$PATH" "$script" "$@" 2>&1); status=$?; }
url=https://localhost:1/api/v1
signs_in="$url/auth/login/mobile||{\"usernameOrEmail\":\"admin\",\"password\":\"made-up-words\"}"
changes="$url/users/me/password|Bearer a-token|{\"currentPassword\":\"made-up-words\",\"newPassword\":\"new \\\"words\\\" here\"}"

echo 'first-sign-in.sh'

fresh
run --env-file a.env --env-file 'b c.env' x.yml "$url"
assert_eq 'it exits 0 and prints nothing' '0:' "$status:$out"
assert_eq 'it signs in with the logged passphrase and changes it' "$signs_in
$changes" "$(cat "$state/requests")"
assert_contains 'it reads the log of the named stack' 'compose --env-file a.env --env-file b c.env -f x.yml logs' "$(cat "$state/docker")"
assert_lacks 'it puts no passphrase on a command line' words "$(cat "$state/arguments")"

fresh
printf '%s\n' 429 429 >"$state/mobile-status"
run x.yml "$url"
assert_ran 'a rate limit is waited out' 0 'rate limited; waiting a minute' "$status" "$out"
assert_eq 'a minute each time' $'60\n60' "$(cat "$state/sleeps")"
assert_eq 'and the same request is sent again' "$signs_in
$signs_in
$signs_in
$changes" "$(cat "$state/requests")"

fresh
touch "$state/no-password"
run x.yml "$url"
assert_ran 'a log without a passphrase fails' 1 "cannot read the admin's temporary passphrase" "$status" "$out"
assert_no_path 'and nobody signs in' "$state/requests"

for answer in 401 refused; do
  fresh
  echo "$answer" >"$state/mobile-status"
  run x.yml "$url"
  assert_ran "a sign-in that fails ($answer) says so" 1 'cannot sign in as the admin' "$status" "$out"
  assert_eq "and changes nothing ($answer)" "$signs_in" "$(cat "$state/requests")"
done

fresh
echo 400 >"$state/password-status"
run x.yml "$url"
assert_ran 'a refused passphrase says so' 1 "cannot change the admin's temporary passphrase" "$status" "$out"

fresh
usage='usage: scripts/first-sign-in.sh'
for arguments in '' x.yml 'x.yml url more' --env-file '--env-file a.env x.yml'; do
  read -ra words <<<"$arguments"
  run "${words[@]}"
  assert_ran "'$arguments' is a usage error" 2 "$usage" "$status" "$out"
done
out=$(FAKE_STATE="$state" PATH="$work/bin:$PATH" "$script" x.yml "$url" </dev/null 2>&1); status=$?
assert_ran 'no new passphrase is a usage error' 2 "$usage" "$status" "$out"
assert_no_path 'a usage error reads no log' "$state/docker"

finish_tests
