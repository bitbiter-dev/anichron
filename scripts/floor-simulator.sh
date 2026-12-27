#!/usr/bin/env bash
# Usage: scripts/floor-simulator.sh
#
# Opens the running testbed (scripts/testbed.sh) in real iOS Safari at the
# browser floor (ADR 0027), on an iPhone simulator on this Mac, for the
# hands-on wizard's "Browser floor" area (scripts/hands-on.sh). It drives no
# screen. It:
#   1. takes the floor from the UI's `browser-floor` script: the lowest iOS
#      Safari, a range at its low end;
#   2. takes the testbed's URL from `scripts/testbed.sh phone`. It must be
#      HTTPS (Tailscale), or Safari drops the session cookie;
#   3. takes the newest installed Xcode that runs that iOS version, and
#      downloads the version (several GB) when no Xcode has it yet. A newer
#      Xcode may refuse to download a version it can still run: the failure then
#      says how to import Apple's disk image by hand;
#   4. boots the simulator anichron-floor on it, created when missing on the
#      newest plain iPhone ("iPhone 15") that version supports;
#   5. fails unless the simulator's Safari is the floor's version, then opens
#      the URL and relaunches Safari on it: Safari 17.4 and 17.5 can hide a
#      tab from Web Inspector, but not a restored one (WebKit bug 271134,
#      fixed in 17.6).
# Needs Xcode, not only the command line tools. xcode-select stays as it is.
#
# For its tests: XCODES_DIR, where Xcode*.app are (default /Applications), and
# TESTBED, the testbed script.
#
# Exit: 0 opened; 1 a step failed, the reason on stderr; 2 usage.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
xcodes="${XCODES_DIR:-/Applications}"
name=anichron-floor

case "${1:-}" in
  -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
esac
[ "$#" -eq 0 ] || { echo 'usage: scripts/floor-simulator.sh' >&2; exit 2; }

say() { printf 'floor-simulator: %s\n' "$*" >&2; }
die() { say "$*"; exit 1; }

# is_floor <version>: whether it is the floor, a patch release of it included.
is_floor() { case "$1" in "$floor" | "$floor".*) return 0 ;; *) return 1 ;; esac; }

# installed_xcodes: each Xcode's developer folder, the newest version first.
installed_xcodes() {
  local app version
  for app in "$xcodes"/Xcode*.app; do
    [ -d "$app" ] || continue
    version="$(DEVELOPER_DIR="$app/Contents/Developer" xcodebuild -version | awk '/^Xcode / { print $2 }')" || continue
    printf '%s\t%s\n' "$version" "$app/Contents/Developer"
  done | sort -t "$(printf '\t')" -k1,1Vr | cut -f2
}

# runtime_in <developer folder>: the floor's runtime as JSON, when that Xcode can run it.
runtime_in() {
  DEVELOPER_DIR="$1" xcrun simctl list runtimes -j | jq -c --arg floor "$floor" '
    first(.runtimes[]
      | select(.platform == "iOS" and .isAvailable and (.version == $floor or (.version | startswith($floor + ".")))))'
}

# find_runtime <developer folder>...: sets developer to the first Xcode that runs the floor, and runtime.
# Ends the script when no Xcode's runtimes could be listed.
find_runtime() {
  local listed=false
  for developer in "$@"; do
    runtime="$(runtime_in "$developer")" || continue
    listed=true
    [ -z "$runtime" ] || return 0
  done
  "$listed" || die "could not list the simulator runtimes of any Xcode in $xcodes (above)"
  return 1
}

# choose_xcode: sets developer and runtime, downloading the runtime when no Xcode has it.
choose_xcode() {
  local found folder
  mapfile -t found < <(installed_xcodes)
  [ "${#found[@]}" -gt 0 ] || die "no usable Xcode in $xcodes: install it from the App Store or developer.apple.com, and open it once"
  ! find_runtime "${found[@]}" || return 0
  for folder in "${found[@]}"; do
    say "downloading iOS $floor with $folder"
    DEVELOPER_DIR="$folder" xcodebuild -downloadPlatform iOS -buildVersion "$floor" >&2 || continue
    find_runtime "${found[@]}" \
      || die "iOS $floor is downloaded, but no Xcode in $xcodes runs it: install an older Xcode beside it"
    return 0
  done
  die "no Xcode in $xcodes could download iOS $floor (above). A newer Xcode may still run it from Apple's disk image:
  1. sign in at https://developer.apple.com/download/all/ and download \"iOS $floor Simulator Runtime\"; when it isn't listed, Apple offers none
  2. DEVELOPER_DIR='${found[0]}' xcodebuild -importPlatform <the .dmg>
  3. run scripts/floor-simulator.sh again; when it fails here once more, install an older Xcode beside this one"
}

# simulator: the anichron-floor simulator's id on the runtime, created when missing.
simulator() {
  local id type
  id="$(xcrun simctl list devices -j | jq -r --arg runtime "$(jq -r .identifier <<<"$runtime")" --arg name "$name" '
    first(.devices[$runtime][]? | select(.name == $name and .isAvailable) | .udid)')" \
    || die 'could not list the simulators'
  if [ -z "$id" ]; then
    type="$(jq -r '[.supportedDeviceTypes[] | select(.name | test("^iPhone [0-9]+$"))]
      | max_by(.name | ltrimstr("iPhone ") | tonumber) | .identifier // empty' <<<"$runtime")" \
      || die "could not read the iPhones iOS $floor supports"
    [ -n "$type" ] || die "iOS $floor supports no plain iPhone"
    id="$(xcrun simctl create "$name" "$type" "$(jq -r .identifier <<<"$runtime")")" || die "could not create the simulator"
  fi
  printf '%s\n' "$id"
}

floor="$(pnpm --dir "$root/src/Anichron.UI" --silent browser-floor | awk '$1 == "ios_saf" { print $2 }')" || die 'browser-floor failed'
floor="${floor%%-*}"
[ -n "$floor" ] || die 'the browserslist query resolves to no ios_saf version'

shown="$("${TESTBED:-$root/scripts/testbed.sh}" phone)" || die 'the testbed is not ready (above): run scripts/testbed.sh first'
url="$(sed -n 's/^Anichron testbed: //p' <<<"$shown")"
case "$url" in
  https://*) ;;
  *) die "the testbed is at ${url:-no URL}: signing in needs HTTPS, so install Tailscale and run scripts/testbed.sh again" ;;
esac

choose_xcode
export DEVELOPER_DIR="$developer"
udid="$(simulator)"
say "booting $name, iOS $floor, with $developer"
xcrun simctl bootstatus "$udid" -b >&2 || die 'the simulator did not boot'
system="$(xcrun simctl getenv "$udid" SIMULATOR_ROOT)" || die "could not find the simulator's system"
safari="$(plutil -extract CFBundleShortVersionString raw -o - "$system/Applications/MobileSafari.app/Info.plist")" \
  || die "could not read the simulator's Safari version"
is_floor "$safari" || die "the simulator's Safari is $safari, not the floor's $floor"

# Xcode 27 shows simulators in DeviceHub.app, an older one in Simulator.app.
viewer="$developer/Applications/Simulator.app"
[ -d "$viewer" ] || viewer="$developer/../Applications/DeviceHub.app"
open -a "$viewer" --args -CurrentDeviceUDID "$udid" || die "could not show the simulator with $viewer"
xcrun simctl openurl "$udid" "$url" || die "could not open $url"
sleep 5 # Safari saves the tab it restores
xcrun simctl terminate "$udid" com.apple.mobilesafari || say 'Safari had already closed'
xcrun simctl launch "$udid" com.apple.mobilesafari >&2 || die 'could not reopen Safari'
printf 'Opened %s in Safari %s on %s. When it shows another page, open that address there.\nNow run scripts/hands-on.sh and choose "iOS simulator, browser floor".\n' "$url" "$safari" "$name"
