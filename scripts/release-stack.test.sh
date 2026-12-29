#!/usr/bin/env bash
# Tests for release-stack.sh. Run: scripts/verify.sh script-tests scripts/release-stack.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/release-stack.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir "$work/bin"
state="$work/state"

# A fake docker: each call is a line of $state/calls, its compose options left out. `up` records its
# environment. $state/<command>-fails makes a command fail, $state/ps is what `ps --format json` prints, and
# psql answers with the lines of $state/answers in turn, the last one again and again; with $state/slow-end
# it goes on for a moment after its answer. A fake curl is the API: each request's path, token and body is
# a line of $state/requests. $state/clipboard and $state/opened are what pbcopy and open were given.
# $state/left-ps, left-volume and left-network are what an earlier run left.
cat >"$work/bin/docker" <<'FAKE'
#!/usr/bin/env bash
args=" $* "
if [ "$1" != compose ]; then
  [[ "$args" = *' --filter label=com.docker.compose.project=anichron-release '* ]] || exit 9
  [ ! -e "$FAKE_STATE/list-$1-fails" ] || { echo "$1: no" >&2; exit 1; }
  [ ! -e "$FAKE_STATE/left-$1" ] || echo left
  exit 0
fi
[ "$1 $2 $3" = 'compose --progress quiet' ] || { [ "$1" = compose ] && [ "$2" = --env-file ]; } || exit 9
command=''
for word in "$@"; do
  case "$word" in down|pull|up|exec|ps|logs|port) command="$word"; break ;; esac
done
if [ "$command" = down ]; then
  [[ "$args" = *' --project-name anichron-release '* ]] || exit 9
else
  [[ "$args" = *' --env-file /dev/null '*'/src/docker-compose.release.yml '* ]] || exit 9
fi
echo "$command${args#* "$command"}" >>"$FAKE_STATE/calls"
[ ! -e "$FAKE_STATE/$command-fails" ] || { echo "$command: no" >&2; exit 1; }
case "$args" in
  *' up '*) env | grep -E '^(ANICHRON_VERSION|DOCKERHUB_USERNAME|DB_PW|DB_RUNTIME_PW|JWT_SECRET|TZ)=' | sort >"$FAKE_STATE/env" ;;
  *' psql '*)
    head -n 1 "$FAKE_STATE/answers"
    if [ -e "$FAKE_STATE/slow-end" ]; then exec >/dev/null; "$FAKE_SLEEP" 0.2; fi
    [ "$(wc -l <"$FAKE_STATE/answers")" -eq 1 ] || sed -i.bak 1d "$FAKE_STATE/answers" ;;
  *' ps --all '*) cat "$FAKE_STATE/ps" ;;
  *' ps --quiet '*) [ -e "$FAKE_STATE/worker-stopped" ] || echo container ;;
  *' port anichron-api 8080 '*) echo 127.0.0.1:8091 ;;
  *' logs '*' anichron-migrate '*) [ -e "$FAKE_STATE/no-password" ] || echo "Temporary password for admin 'admin': made-up-words (sign in and change it)" ;;
  *' logs '*) echo "log of $(sed 's/.* //' <<<"$*")" ;;
esac
FAKE
cat >"$work/bin/gh" <<'FAKE'
#!/usr/bin/env bash
[ "$*" = 'variable get DOCKERHUB_USERNAME' ] && [ ! -e "$FAKE_STATE/gh-fails" ] && echo hub
FAKE
cat >"$work/bin/sleep" <<'FAKE'
#!/usr/bin/env bash
echo "$*" >>"$FAKE_STATE/sleeps"
FAKE
cat >"$work/bin/curl" <<'FAKE'
#!/usr/bin/env bash
token='' url=''
for word in "$@"; do
  case "$word" in 'Authorization: '*) token="${word#*: }" ;; http://*) url="$word" ;; esac
done
echo "${url#http://127.0.0.1:8091/api/v1/}|$token|$(jq -c .)" >>"$FAKE_STATE/requests"
[ ! -e "$FAKE_STATE/${url##*/}-fails" ] || { echo 'curl: refused' >&2; exit 22; }
printf '%s\n200' '{"accessToken":"a-token"}'
FAKE
cat >"$work/bin/pbcopy" <<'FAKE'
#!/usr/bin/env bash
[ ! -e "$FAKE_STATE/no-desktop" ] && cat >"$FAKE_STATE/clipboard"
FAKE
cat >"$work/bin/open" <<'FAKE'
#!/usr/bin/env bash
[ ! -e "$FAKE_STATE/no-desktop" ] && echo "$*" >"$FAKE_STATE/opened"
FAKE
chmod +x "$work/bin"/*

fresh() {
  rm -rf "$state"
  mkdir "$state"
  touch "$state/left-ps"
  echo 'Succeeded|8' >"$state/answers"
  cat >"$state/ps" <<'PS'
{"Service":"anichron-api","State":"running","Health":"healthy","ExitCode":0}
{"Service":"anichron-migrate","State":"exited","Health":"","ExitCode":0}
{"Service":"anichron-worker","State":"running","Health":"","ExitCode":0}
PS
}
real_sleep=$(command -v sleep)
run() { env -u DOCKERHUB_USERNAME FAKE_STATE="$state" FAKE_SLEEP="$real_sleep" PATH="$work/bin:$PATH" "$script" "$@"; }
commands() { cut -d' ' -f1 "$state/calls" | tr '\n' ' '; }
setting() { sed -n "s/^$1=//p" "$state/env"; }

echo 'release-stack.sh'

fresh
out=$(run start sha-0123456 2>"$work/err"); status=$?
assert_ran 'a stack that comes up exits 0' 0 '' "$status" "$out$(cat "$work/err")"
password=$(cat "$state/clipboard")
if [[ "$password" =~ ^[0-9a-f]{32}$ ]]; then pass 'it copies a new password'; else fail 'it copies a new password' 'random hex' "$password"; fi
assert_eq 'it prints the URL, the user and the password' "URL:      http://localhost:8091
User:     admin
Password: $password
The password is on your clipboard.
The site opens in your browser." "$out"
assert_eq 'it opens the site' 'http://localhost:8091' "$(cat "$state/opened")"
assert_eq 'it changes the temporary password as the admin' "auth/login/mobile||{\"usernameOrEmail\":\"admin\",\"password\":\"made-up-words\"}
users/me/password|Bearer a-token|{\"currentPassword\":\"made-up-words\",\"newPassword\":\"$password\"}" "$(cat "$state/requests")"
assert_contains 'it first removes what an earlier run left, then pulls' 'down pull up ' "$(commands)"
assert_contains 'it removes the volumes' 'down --volumes --remove-orphans' "$(cat "$state/calls")"
assert_contains 'it waits for the services' 'up --detach --wait --wait-timeout' "$(cat "$state/calls")"
assert_eq 'it runs the version asked for' sha-0123456 "$(setting ANICHRON_VERSION)"
assert_eq 'it reads the namespace from the repository' hub "$(setting DOCKERHUB_USERNAME)"
first=$(setting DB_PW)
for secret in DB_PW DB_RUNTIME_PW JWT_SECRET; do
  if [[ "$(setting "$secret")" =~ ^[0-9a-f]{48,}$ ]]; then pass "it makes $secret"; else fail "it makes $secret" 'random hex' "$(setting "$secret")"; fi
done
assert_eq 'the passwords differ' 3 "$(for secret in DB_PW DB_RUNTIME_PW JWT_SECRET; do setting "$secret"; done | sort -u | wc -l | tr -d ' ')"

fresh
DOCKERHUB_USERNAME=mira FAKE_STATE="$state" PATH="$work/bin:$PATH" "$script" start sha-0123456 >/dev/null 2>&1
assert_eq 'a namespace in the environment comes first' mira "$(setting DOCKERHUB_USERNAME)"
if [ "$first" != "$(setting DB_PW)" ]; then pass 'the next run has other secrets'; else fail 'the next run has other secrets' 'another password' "$first"; fi

fresh
printf '%s\n' '|0' 'Running|0' 'Running|3' 'Succeeded|0' 'Succeeded|8' >"$state/answers"
out=$(run start sha-0123456 2>&1); status=$?
assert_ran 'it waits for the crawl and its thumbnails' 0 'Password: ' "$status" "$out"
assert_eq 'one pause for each answer that is not there yet' 4 "$(wc -l <"$state/sleeps" | tr -d ' ')"

fresh
touch "$state/slow-end"
printf '%s\n' '|0' 'Running|0' 'Succeeded|8' >"$state/answers"
out=$(run start sha-0123456 2>&1); status=$?
assert_ran 'a query ends before the next one starts' 0 'Password: ' "$status" "$out"
assert_eq 'so each answer is read once' 2 "$(wc -l <"$state/sleeps" | tr -d ' ')"

# refuses <label> <needle>: start fails with <needle>.
refuses() {
  out=$(run start sha-0123456 2>&1); status=$?
  assert_ran "$1" 1 "$2" "$status" "$out"
  assert_lacks "$1: gives no password" 'Password: ' "$out"
}

fresh
touch "$state/gh-fails"
refuses 'no namespace' 'cannot read the repository variable DOCKERHUB_USERNAME'

fresh
touch "$state/down-fails"
refuses 'an earlier stack that stays' 'cannot remove the stack'
assert_lacks 'it starts nothing on it' 'up ' "$(commands)"

fresh
touch "$state/pull-fails"
refuses 'images that are not there' 'cannot pull the images at sha-0123456'
assert_lacks 'it starts nothing without them' 'up ' "$(commands)"

fresh
touch "$state/up-fails"
sed -i.bak '/anichron-migrate/s/"ExitCode":0/"ExitCode":1/;/anichron-api/s/running/created/' "$state/ps"
refuses 'a migration that fails' 'the stack did not start'
assert_contains 'it shows the log of what failed, not of what waits for it' "the end of anichron-migrate's log:" "$out"

fresh
touch "$state/up-fails"
sed -i.bak '/anichron-api/s/"healthy"/"unhealthy"/' "$state/ps"
refuses 'an API that is unhealthy' 'the stack did not start'
assert_contains 'it shows the API log' 'log of anichron-api' "$out"

fresh
touch "$state/up-fails"
sed -i.bak '/anichron-worker/s/running/exited/' "$state/ps"
refuses 'a Worker that stops with no error' 'the stack did not start'
assert_contains 'it shows the Worker log' 'log of anichron-worker' "$out"

fresh
touch "$state/up-fails" "$state/ps-fails"
refuses 'a stack docker says nothing about' 'the stack did not start'
assert_lacks 'it shows no log' "'s log:" "$out"

fresh
echo 'Failed|0' >"$state/answers"
refuses 'a crawl that fails' 'the crawl of the photos failed'
assert_contains 'its log is the Worker'"'"'s' 'log of anichron-worker' "$out"

fresh
echo 'Running|0' >"$state/answers"
touch "$state/worker-stopped"
refuses 'a Worker that stops while it crawls' 'the Worker stopped'

fresh
echo 'Running|0' >"$state/answers"
refuses 'a crawl that never ends' 'the Worker took in no photos in time'

fresh
touch "$state/exec-fails"
refuses 'a database that does not answer' 'cannot read the database'
assert_contains 'its log is the database'"'"'s' 'log of anichron-db' "$out"

fresh
touch "$state/no-password"
refuses 'a stack without a temporary password' "cannot read the admin's temporary passphrase"

fresh
touch "$state/mobile-fails"
refuses 'a sign-in that fails' 'cannot sign in'
assert_contains 'its log is the API'"'"'s' 'log of anichron-api' "$out"

fresh
touch "$state/password-fails"
refuses 'a password that cannot be changed' "cannot change the admin's temporary passphrase"

fresh
touch "$state/port-fails"
refuses 'an API without a port' 'cannot read the port of the API'

fresh
touch "$state/no-desktop"
out=$(run start sha-0123456 2>&1); status=$?
assert_ran 'without a clipboard it says so' 0 'Copy the password yourself' "$status" "$out"
assert_contains 'without a browser too' 'Open the URL yourself' "$out"
assert_lacks 'it colours nothing unasked' $'\033' "$out"
out=$(ANICHRON_COLOR=1 run start sha-0123456 2>&1)
assert_contains 'asked to, it colours a warning' $'\033[33mOpen the URL yourself: no browser opened.\033[0m' "$out"
touch "$state/mobile-fails"
out=$(ANICHRON_COLOR=1 run start sha-0123456 2>&1)
assert_contains 'and an error' $'the admin\'s first sign-in failed\033[0m' "$out"

fresh
out=$(run stop 2>&1); status=$?
assert_ran 'stop removes the stack' 0 '' "$status" "$out"
assert_eq 'stop does nothing else' 'down ' "$(commands)"

for kind in volume network; do
  fresh
  rm "$state/left-ps"
  touch "$state/left-$kind"
  run stop >/dev/null 2>&1
  assert_eq "stop removes a $kind alone" 'down ' "$(commands)"
done

fresh
rm "$state/left-ps"
out=$(run stop 2>&1); status=$?
assert_ran 'with nothing left, stop exits 0' 0 '' "$status" "$out"
assert_no_path 'and asks for no removal' "$state/calls"

for kind in ps volume network; do
  fresh
  touch "$state/list-$kind-fails"
  out=$(run stop 2>&1); status=$?
  assert_ran "a docker that cannot list what is left ($kind) says so" 1 'cannot remove the stack' "$status" "$out"
done

fresh
touch "$state/down-fails"
out=$(run stop 2>&1); status=$?
assert_ran 'a stop that fails says so' 1 'cannot remove the stack' "$status" "$out"

fresh
for arguments in '' start 'start a b' 'stop now' restart 'start -x' 'start a/b'; do
  read -ra words <<<"$arguments"
  out=$(run "${words[@]}" 2>&1); status=$?
  assert_ran "'$arguments' is a usage error" 2 'usage' "$status" "$out"
done
assert_no_path 'a usage error runs nothing' "$state/calls"
assert_exit '--help prints the header' 0 'Usage: scripts/release-stack.sh' "$script" --help

finish_tests
