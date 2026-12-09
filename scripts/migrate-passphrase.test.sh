#!/usr/bin/env bash
# Tests for migrate-passphrase.sh. Run: scripts/migrate-passphrase.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/migrate-passphrase.sh"
failures=0
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

assert_run() {
  local label="$1" expected_status="$2" expected_out="$3"; shift 3
  local out status
  out=$(PATH="$work/bin:$PATH" "$script" "$@" 2>&1); status=$?
  if [ "$status" -ne "$expected_status" ]; then
    fail "$label" "exit $expected_status" "exit $status with: $out"
  elif [ "$out" != "$expected_out" ]; then
    fail "$label" "$expected_out" "$out"
  else
    pass "$label"
  fi
}

# A fake docker that records its arguments and prints $work/log as the container's log.
mkdir -p "$work/bin"
cat > "$work/bin/docker" <<FAKE
#!/usr/bin/env bash
printf '%s\n' "\$*" > "$work/args"
[ -f "$work/fail" ] && { echo 'no such service' >&2; exit 3; }
cat "$work/log"
FAKE
chmod +x "$work/bin/docker"

line() {
  printf 'warn: Anichron.API.Services.BootstrapSeeder[0]\n'
  printf "      Temporary password for admin '%s': %s (it must be changed at first sign-in; pass ADMIN_RESET=true only to a one-shot \`docker compose run --rm anichron-migrate\`)\n" "$1" "$2"
}

echo "migrate-passphrase"

{
  printf 'info: Anichron.Core.Data.AnichronDbContext[0]\n      Database migration applied successfully.\n'
  line admin meteor-dragon-slash
} > "$work/log"
assert_run 'prints the seeded passphrase' 0 'meteor-dragon-slash' src/docker-compose.e2e.yml
args=$(cat "$work/args")
[ "$args" = 'compose -f src/docker-compose.e2e.yml logs --no-color --no-log-prefix anichron-migrate' ] \
  && pass 'reads the named compose file'"'"'s anichron-migrate' \
  || fail 'reads the named compose file'"'"'s anichron-migrate' 'compose -f src/docker-compose.e2e.yml logs ...' "$args"

{ line admin meteor-dragon-slash; line alice zoologist-abacus-zoom; } > "$work/log"
assert_run 'a reused container prints the last run'"'"'s passphrase' 0 'zoologist-abacus-zoom' x.yml

printf 'info: x[0]\n      Database migration applied successfully.\n' > "$work/log"
assert_run 'no passphrase line fails' 1 'anichron-migrate logged no temporary password (x.yml)' x.yml

line admin meteor-dragon-slash > "$work/log"; touch "$work/fail"
assert_run 'a docker failure fails' 1 'no such service' x.yml
rm "$work/fail"

assert_run 'env files go to docker compose before the compose file' 0 'meteor-dragon-slash' \
  --env-file a.env --env-file 'b c.env' x.yml
args=$(cat "$work/args")
[ "$args" = 'compose --env-file a.env --env-file b c.env -f x.yml logs --no-color --no-log-prefix anichron-migrate' ] \
  && pass 'passes each env file' \
  || fail 'passes each env file' 'compose --env-file a.env --env-file b c.env -f x.yml logs ...' "$args"

usage='usage: scripts/migrate-passphrase.sh [--env-file <file>]... <compose-file>'
assert_run 'no compose file is a usage error' 2 "$usage"
assert_run 'two arguments are a usage error' 2 "$usage" a.yml b.yml
assert_run 'an env file without a compose file is a usage error' 2 "$usage" --env-file a.env
assert_run 'a trailing --env-file without its file is a usage error' 2 "$usage" --env-file

if [ "$failures" -eq 0 ]; then
  echo 'all tests passed'
else
  echo "$failures migrate-passphrase test(s) failed"
  exit 1
fi
