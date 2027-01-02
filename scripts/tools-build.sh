#!/usr/bin/env bash
# Usage: scripts/tools-build.sh <pid>
#
# Prints the path of an Anichron.Tools.dll built from this checkout's
# src/Anichron.Tools as it is now, uncommitted files included. The build stays
# whole while process <pid> runs, whatever becomes of the worktree.
#
# Builds are kept in anichron-tools/ under the common git dir, shared by every
# worktree, each in a directory named by the hash of all it was built from
# (`inputs`, and the SDK). A finished build of the same inputs is used at once.
# Otherwise the caller builds, under the `tools-build` lock
# (scripts/with-lock.sh), looking every second.
#
# In a build's directory:
#   users/<pid>  names a process that runs the build (scripts/processes.sh);
#   ready        says that it may be used; its timestamp is the last use.
# A directory gets its key as its name, and loses it, by one rename, so one
# under a key is whole, also without `ready` (a sweep was stopped). One named
# building.* is unfinished, abandoned, or serves only the call that built it,
# because an input changed meanwhile or could not be read.
#
# A build compiles in its own directory, never through the worktree's obj/,
# which another build may be writing without this lock. It leaves out the style
# and analyzer rules, which the `build` check holds: a violation must not stop
# the tool that starts its fixer.
#
# After a build, a sweep removes the builds no live process uses: building.* at
# once, the others a day after their last use.
#
# Exit 0: the path is printed. Exit 1: it did not build; the build's output on
# stderr. Exit 2: usage. A signal's code while it waits for the lock.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
# shellcheck source=processes.sh
source scripts/processes.sh

# The files the build reads, each ended by a NUL; with a find condition, those
# that meet it.
inputs() {
  find -L src/Anichron.Tools ! -type d \
    \( ! -path 'src/Anichron.Tools/StrykerOutput/*' -o -iname '*.cs' \) "$@" -print0 \
    && find -L . src -maxdepth 1 ! -type d \
      \( -name 'Directory.*' -o -name .editorconfig -o -name .globalconfig -o -name global.json -o -iname nuget.config \) \
      "$@" -print0 \
    && find -L scripts/tools-build.sh "$@" -print0
}

# The hash of the inputs' paths and contents, and of the SDK. Fails when one
# cannot be read; the build then serves one call.
input_key() {
  local sdk files
  sdk=$(dotnet --version 2>/dev/null) && [ -n "$sdk" ] || return
  files=$(inputs | LC_ALL=C sort -z | xargs -0 shasum -a 256) || return
  printf '%s\n%s\n' "$sdk" "$files" | shasum -a 256 | cut -d' ' -f1
}

# unchanged_since <file>: no input, nor a directory of the project, changed
# after the file was written, not even to be put back.
unchanged_since() {
  local later
  later=$(
    inputs -cnewer "$1" | tr '\0' '\n' \
      && find -L src/Anichron.Tools -path src/Anichron.Tools/StrykerOutput -prune -o -type d -cnewer "$1" -print
  ) && [ -z "$later" ]
}

mark() { ln -sfn "$me" "$1/users/$pid"; }

# reuse <build>: marks it and says whether it may be used. The mark comes
# before the look at `ready`, and a sweep takes `ready` away before it reads
# the marks, so one of them always sees the other.
reuse() { mark "$1" 2>/dev/null && touch -c "$1/ready" && [ -e "$1/ready" ]; }

# in_use <build>: a live process is marked. Removes the marks of ended ones,
# each moved aside first: its pid's new owner may be replacing it.
in_use() {
  local user used=false
  for user in "$1"/users/*; do
    [ -L "$user" ] || continue
    if alive "$(readlink "$user")"; then
      used=true
    elif ! mv "$user" "$user~"; then
      used=true
    elif alive "$(readlink "$user~")"; then
      mv "$user~" "$user"
      used=true
    else
      rm "$user~"
    fi
  done
  $used
}

# Runs under the lock.
sweep() {
  local dir away
  for dir in "$builds"/*; do
    [ "$dir" != "$out" ] || continue
    case "$dir" in
      "$builds"/building.*)
        in_use "$dir" || rm -rf "$dir"
        continue
        ;;
    esac
    if [ -e "$dir/ready" ]; then
      [ -n "$(find "$dir/ready" -mmin +1440)" ] || continue
      rm "$dir/ready" || continue
      if ! in_use "$dir"; then
        away=$(mktemp -d "$builds/building.XXXXXXXX") && mv "$dir" "$away/" && rm -rf "$away"
        continue
      fi
    fi
    : >"$dir/ready"
  done
}

# use_kept <key>: gives up the build in `out` for the one kept under the key.
use_kept() {
  rm -rf "$out"
  out="$builds/$1"
  mark "$out"
  touch "$out/ready"
}

# Runs under the lock; sets `out` to the build.
build() {
  local key
  mkdir -p "$builds"
  out=$(mktemp -d "$builds/building.XXXXXXXX")
  : >"$out/started"
  key=$(input_key) || key=''
  if [ -n "$key" ] && [ -d "$builds/$key" ]; then
    use_kept "$key"
    return
  fi

  mkdir "$out/users"
  mark "$out"
  if ! relay dotnet build src/Anichron.Tools -o "$out" -p:ArtifactsPath="$out/artifacts" \
    -p:EnforceCodeStyleInBuild=false -p:RunAnalyzers=false -v quiet -nologo >"$out/build.log" 2>&1; then
    cat "$out/build.log" >&2
    rm -rf "$out"
    exit 1
  fi
  rm -rf "$out/artifacts"
  if [ -n "$key" ] && [ "$(input_key || true)" = "$key" ] && unchanged_since "$out/started"; then
    if [ -d "$builds/$key" ]; then
      use_kept "$key"
    else
      : >"$out/ready"
      mv "$out" "$builds/$key"
      out="$builds/$key"
    fi
  fi
  sweep || true
}

# --locked: this script's own second call, holding the lock.
locked=false
if [ "${1:-}" = --locked ]; then
  locked=true
  shift
fi
if [ "$#" -ne 1 ] || [[ ! "$1" =~ ^[0-9]+$ ]]; then
  echo 'usage: tools-build.sh <pid>' >&2
  exit 2
fi
pid="$1"
me=$(identity "$pid")
[ "$me" != "$pid@" ] || { echo "tools-build: no process $pid" >&2; exit 2; }
builds="$(git rev-parse --path-format=absolute --git-common-dir)/anichron-tools"

if $locked; then
  build
else
  key=$(input_key) || key=''
  if [ -z "$key" ] || ! reuse "$builds/$key"; then
    export WITH_LOCK_POLL_SECONDS=1
    exec scripts/with-lock.sh tools-build scripts/tools-build.sh --locked "$pid"
  fi
  out="$builds/$key"
fi
echo "$out/Anichron.Tools.dll"
