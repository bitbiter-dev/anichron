#!/usr/bin/env bash
# Tests for floor-simulator.sh, with fake Apple tools, pnpm and testbed. Run: scripts/verify.sh script-tests scripts/floor-simulator.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/floor-simulator.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/bin"

# The fakes read their state from $work/state and log every call that changes something to $work/calls:
#   resolved          what `browser-floor` prints
#   testbed           what `testbed.sh phone` prints; missing: it fails
#   offered           the iOS version Apple offers for download; missing: none
#   runtimes          an installed runtime per line: <version> <Xcode version that runs it, or any>
#   simctl-broken     the Xcode versions whose runtimes can't be listed; missing: none
#   devices           simctl's devices JSON
#   safari            MobileSafari's version
#   safari-closed     present: Safari is not running when it is closed
fake() { printf '#!/usr/bin/env bash\nstate=%q; calls=%q\n%s\n' "$work/state" "$work/calls" "$2" > "$work/bin/$1"; chmod +x "$work/bin/$1"; }

fake pnpm 'case "$*" in *"/src/Anichron.UI --silent browser-floor") cat "$state/resolved" ;; *) echo "unexpected pnpm $*" >&2; exit 1 ;; esac'

fake testbed.sh '[ "$*" = phone ] || exit 2
cat "$state/testbed" 2>/dev/null || { echo "testbed: nothing runs" >&2; exit 1; }'

fake xcodebuild 'version="$(cat "$DEVELOPER_DIR/version")"
case "$*" in
  -version) [ "$version" != broken ] || { echo "license not accepted" >&2; exit 69; }
    printf "Xcode %s\nBuild version 1A1\n" "$version" ;;
  "-downloadPlatform iOS -buildVersion "*)
    echo "download $4 with $version" >> "$calls"
    [ "$4" = "$(cat "$state/offered" 2>/dev/null)" ] || { echo "iOS $4 is not available for download." >&2; exit 70; }
    echo "$4 $(cat "$state/runs-in" 2>/dev/null || echo any)" >> "$state/runtimes" ;;
  *) echo "unexpected xcodebuild $*" >&2; exit 1 ;;
esac'

fake xcrun 'version="$(cat "$DEVELOPER_DIR/version")"
shift
case "$1 $2" in
  "list runtimes")
    ! grep -qxF "$version" "$state/simctl-broken" 2>/dev/null || { echo "CoreSimulator is out of date" >&2; exit 1; }
    jq -Rn --arg xcode "$version" "{runtimes: [inputs | split(\" \") | {
      platform: (.[2] // \"iOS\"), version: .[0], isAvailable: (.[1] == \"any\" or .[1] == \$xcode),
      identifier: \"runtime-\(.[0])\",
      supportedDeviceTypes: ([\"iPhone SE (3rd generation)\", \"iPhone 9\", \"iPhone 15\", \"iPhone 15 Pro Max\", \"iPad Air\"]
        | map({name: ., identifier: \"type \(.)\"}))}]}" "$state/runtimes" ;;
  "list devices") cat "$state/devices" ;;
  "create "*) echo "create $2 | $3 | $4 with $version" >> "$calls"; echo NEW ;;
  "bootstatus "*) echo "boot $2 $3 with $version" >> "$calls" ;;
  "getenv "*) echo "/system-of-$2" ;;
  "openurl "*) echo "openurl $2 $3" >> "$calls" ;;
  "terminate "*) echo "$1 $2 $3" >> "$calls"; [ ! -e "$state/safari-closed" ] ;;
  "launch "*) echo "$1 $2 $3" >> "$calls" ;;
  *) echo "unexpected simctl $*" >&2; exit 1 ;;
esac'

fake plutil '[ "$*" = "-extract CFBundleShortVersionString raw -o - /system-of-$(cat "$state/udid")/Applications/MobileSafari.app/Info.plist" ] \
  || { echo "unexpected plutil $*" >&2; exit 1; }
cat "$state/safari"'

fake sleep 'echo "sleep" >> "$calls"'

fake open 'echo "open $*" >> "$calls"'

# xcode <app> <version>: one that shows simulators in Simulator.app.
xcode() { mkdir -p "$work/apps/$1/Contents/Developer/Applications/Simulator.app"; printf '%s\n' "$2" > "$work/apps/$1/Contents/Developer/version"; }

# a_mac: one Xcode, no floor runtime or simulator yet, Apple offering 17.5, the testbed running over HTTPS.
a_mac() {
  rm -rf "$work/state" "$work/apps" "$work/calls"
  mkdir -p "$work/state" "$work/apps"
  : > "$work/calls"
  xcode Xcode.app 27.1
  printf '%s\n' 'ios_saf 17.5' 'safari 17.4' 'chrome 125' > "$work/state/resolved"
  printf '\nAnichron testbed: https://laptop.example.ts.net\n  admin  secret\n' > "$work/state/testbed"
  echo 17.5 > "$work/state/offered"
  echo '27.1 any' > "$work/state/runtimes"
  echo '{"devices": {}}' > "$work/state/devices"
  echo 17.5 > "$work/state/safari"
  echo NEW > "$work/state/udid"
}

# run <args...>: sets out and status; calls holds what was changed.
run() {
  out=$(PATH="$work/bin:$PATH" TESTBED="$work/bin/testbed.sh" XCODES_DIR="$work/apps" "$script" "$@" 2>&1); status=$?
  calls=$(cat "$work/calls")
}

apps="$work/apps"

echo "a first run"

a_mac
run
assert_ran "it succeeds and names the next step" 0 'scripts/hands-on.sh' "$status" "$out"
assert_eq "it downloads the runtime, creates the newest plain iPhone, boots it, opens the testbed and relaunches Safari on it" \
"download 17.5 with 27.1
create anichron-floor | type iPhone 15 | runtime-17.5 with 27.1
boot NEW -b with 27.1
open -a $apps/Xcode.app/Contents/Developer/Applications/Simulator.app --args -CurrentDeviceUDID NEW
openurl NEW https://laptop.example.ts.net
sleep
terminate NEW com.apple.mobilesafari
launch NEW com.apple.mobilesafari" "$calls"

echo "a later run"

a_mac
echo '17.5 any' >> "$work/state/runtimes"
echo OLD > "$work/state/udid"
cat > "$work/state/devices" <<'JSON'
{"devices": {
  "runtime-27.1": [{"name": "anichron-floor", "udid": "OTHER-IOS", "isAvailable": true}],
  "runtime-17.5": [{"name": "iPhone 15", "udid": "OTHER-NAME", "isAvailable": true},
                   {"name": "anichron-floor", "udid": "BROKEN", "isAvailable": false},
                   {"name": "anichron-floor", "udid": "OLD", "isAvailable": true}]}}
JSON
run
assert_eq "it succeeds" 0 "$status"
assert_eq "it downloads and creates nothing, and boots the simulator it made on the floor's iOS" \
"boot OLD -b with 27.1
open -a $apps/Xcode.app/Contents/Developer/Applications/Simulator.app --args -CurrentDeviceUDID OLD
openurl OLD https://laptop.example.ts.net
sleep
terminate OLD com.apple.mobilesafari
launch OLD com.apple.mobilesafari" "$calls"

a_mac
echo '17.5 any' >> "$work/state/runtimes"
rm "$work/state/devices"
run
assert_ran "simulators that can't be listed fail" 1 'could not list the simulators' "$status" "$out"
assert_eq "rather than creating another" '' "$calls"

echo "the floor"

a_mac
printf '%s\n' 'chrome 125' 'ios_saf 18.5-18.7' > "$work/state/resolved"
echo 18.5 > "$work/state/offered"
echo 18.5 > "$work/state/safari"
run
assert_eq "a range is its low end" 0 "$status"
assert_contains "which it downloads" 'download 18.5 with' "$calls"

a_mac
printf '17.5.1 any\n17.55 any\n17.5 any tvOS\n' >> "$work/state/runtimes"
echo 17.5.1 > "$work/state/safari"
run
assert_eq "a patch release of the floor is the floor" 0 "$status"
assert_contains "and a longer number or another platform is not" 'runtime-17.5.1 with' "$calls"

a_mac
echo 'chrome 125' > "$work/state/resolved"
run
assert_ran "no iOS Safari in the query fails" 1 'no ios_saf version' "$status" "$out"

a_mac
echo 17.6 > "$work/state/safari"
run
assert_ran "a Safari that is not the floor's fails" 1 "Safari is 17.6, not the floor's 17.5" "$status" "$out"
assert_lacks "before the testbed opens" 'openurl' "$calls"

echo "choosing Xcode"

a_mac
xcode Xcode_9.app 9.4
xcode Xcode_26.app 26.3
xcode Xcode_broken.app broken
echo '17.5 any' >> "$work/state/runtimes"
run
assert_contains "the newest that runs the floor is used, by number, past one that does not start" 'with 27.1' "$calls"

a_mac
xcode Xcode_26.app 26.3
echo '17.5 26.3' >> "$work/state/runtimes"
run
assert_eq "an older Xcode is used when only it runs the floor" 0 "$status"
assert_contains "for every step" 'boot NEW -b with 26.3' "$calls"
assert_lacks "without a download" 'download' "$calls"

a_mac
xcode Xcode_26.app 26.3
echo 26.3 > "$work/state/runs-in"
run
assert_eq "a download that only an older Xcode runs is used by it" 0 "$status"
assert_eq "and is made once" 1 "$(grep -c '^download' <<<"$calls")"
assert_contains "and booted with that Xcode" 'boot NEW -b with 26.3' "$calls"

a_mac
echo 26.3 > "$work/state/runs-in"
run
assert_ran "a download no installed Xcode runs fails" 1 'install an older Xcode' "$status" "$out"

a_mac
xcode Xcode_26.app 26.3
printf '27.1\n26.3\n' > "$work/state/simctl-broken"
run
assert_ran "runtimes no Xcode can list fail" 1 "could not list the simulator runtimes of any Xcode in $apps" "$status" "$out"
assert_contains "with simctl's own words" 'CoreSimulator is out of date' "$out"
assert_eq "before anything is downloaded" '' "$calls"

a_mac
xcode Xcode_26.app 26.3
echo 27.1 > "$work/state/simctl-broken"
echo '17.5 any' >> "$work/state/runtimes"
run
assert_contains "an Xcode that can't list its runtimes is passed over" 'boot NEW -b with 26.3' "$calls"

a_mac
rm "$work/state/offered"
xcode Xcode_26.app 26.3
run
assert_ran "a version Apple does not offer fails" 1 'download "iOS 17.5 Simulator Runtime"' "$status" "$out"
assert_contains "with xcodebuild's own words" 'not available for download' "$out"
assert_contains "and how to import it with the newest Xcode" \
  "DEVELOPER_DIR='$apps/Xcode.app/Contents/Developer' xcodebuild -importPlatform" "$out"
assert_eq "after every Xcode tried" 'download 17.5 with 27.1
download 17.5 with 26.3' "$calls"

a_mac
rm -r "$apps/Xcode.app"
run
assert_ran "no Xcode fails" 1 "no usable Xcode in $apps" "$status" "$out"

a_mac
rm -r "$apps/Xcode.app/Contents/Developer/Applications"
run
assert_eq "an Xcode without Simulator.app succeeds" 0 "$status"
assert_contains "and shows the simulator in DeviceHub" \
  "open -a $apps/Xcode.app/Contents/Developer/../Applications/DeviceHub.app --args -CurrentDeviceUDID NEW" "$calls"

a_mac
touch "$work/state/safari-closed"
run
assert_eq "a Safari that already closed is no failure" 0 "$status"
assert_contains "and is started again" 'launch NEW com.apple.mobilesafari' "$calls"

echo "the testbed"

a_mac
rm "$work/state/testbed"
run
assert_ran "a testbed that is not running fails" 1 'run scripts/testbed.sh first' "$status" "$out"
assert_eq "before anything is downloaded" '' "$calls"

a_mac
printf '\nAnichron testbed: http://127.0.0.1:8090\n' > "$work/state/testbed"
run
assert_ran "a testbed without HTTPS fails" 1 'signing in needs HTTPS' "$status" "$out"
assert_eq "before anything is downloaded" '' "$calls"

echo "usage"

run --bogus
assert_ran "an argument is a usage error" 2 'usage:' "$status" "$out"
run --help
assert_ran "--help prints the header" 0 'Usage: scripts/floor-simulator.sh' "$status" "$out"

finish_tests
