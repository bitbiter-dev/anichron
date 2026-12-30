#!/usr/bin/env bash
# Usage: scripts/actionlint.sh [<workflow>...]
#
# Runs actionlint, from PATH, on a copy of .github/ in which each pinned action
# is read as its major tag, the only name actionlint knows an action's inputs by
# (ADR 0024). A major newer than those it knows is read as the newest it knows,
# and an action it doesn't know at all is named, since its inputs go unchecked.
# An input newer than what actionlint knows is listed in .github/actionlint.yaml.
# A `uses:` that is neither local nor written as ADR 0024's pin, `uses:
# <action>@<sha> # v<version>`, can't be read so, and fails the run.
# <workflow> is a path from the checkout's top level; none for every one. The
# checkout stays as it is.
#
# Exit: actionlint's own; 1 when it passes and a `uses:` can't be read.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
copy=$(mktemp -d "${TMPDIR:-/tmp}/actionlint.XXXXXXXX")
trap 'rm -rf "$copy"' EXIT
cp -R .github "$copy/.github"
mkdir "$copy/.git"
shopt -s nullglob
workflows=("$copy"/.github/workflows/*.yml "$copy"/.github/workflows/*.yaml)
pin='([^ @]+)@[0-9a-f]{40} # v([0-9]+)(\..*)?$'

# unread: each `uses:` that is neither local nor such a pin, with its place.
unread() {
  (cd "$copy" && grep -nE "^([[:space:]]*(-[[:space:]]+)?|[^#\"']*[{]([^#]*,)?[[:space:]]*)[\"']?uses[\"']?[[:space:]]*:" "${workflows[@]#"$copy/"}" /dev/null) \
    | grep -vE "uses: ([\"']?\./|$pin)" || true
}

# pinned: each pinned action and its major, once.
pinned() {
  sed -nE "s|^.*uses: $pin|\\1 \\2|p" "${workflows[@]}" | sort -u
}

# known: each of these actions with a major, down from the pinned one, whose inputs
# actionlint knows: it refuses one that no action has.
known() {
  {
    printf 'on: push\njobs:\n  probe:\n    runs-on: ubuntu-latest\n    steps:\n'
    while read -r action major; do
      for (( ; major > 0; major--)); do
        printf "      - { uses: %s@v%s, with: { no-such-input: '' } }\n" "$action" "$major"
      done
    done < <(pinned)
  } >"$copy/probe.yml"
  { actionlint -shellcheck= -pyflakes= -oneline - <"$copy/probe.yml" || true; } \
    | sed -nE 's/^.*input "no-such-input" is not defined in action "([^"]+)@v([0-9]+)".*$/\1 \2/p'
}

strays=$(unread)
majors=$(known | sort -k1,1 -k2,2nr)
while read -r action major; do
  read_as=$(awk -v action="$action" -v major="$major" '$1 == action && $2 <= major { print $2; exit }' <<<"$majors")
  if [ -z "$read_as" ]; then
    echo "actionlint doesn't know $action@v$major: its inputs go unchecked." >&2
  elif [ "$read_as" != "$major" ]; then
    echo "actionlint doesn't know $action@v$major: read as v$read_as." >&2
  fi
  for workflow in "${workflows[@]}"; do
    sed -E "s|uses: $action@[0-9a-f]{40} # v$major(\..*)?$|uses: $action@v${read_as:-$major}|" "$workflow" >"$copy/tagged"
    cp "$copy/tagged" "$workflow"
  done
done < <(pinned)
cd "$copy"
status=0
SHELLCHECK_OPTS=--severity=warning actionlint "$@" || status=$?
if [ -n "$strays" ]; then
  printf '%s\n' "$strays" | sed 's/$/  <- not written as `uses: <action>@<sha> # v<version>` (ADR 0024): its inputs go unchecked/' >&2
  [ "$status" -ne 0 ] || status=1
fi
exit "$status"
