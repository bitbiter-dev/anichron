#!/usr/bin/env bash
# Usage: scripts/release-wizard.sh
#
# Releases Anichron: takes the maintainer from the version to the published
# release, or goes on with the one an earlier run left open
# (docs/releasing.md). Run it from an up-to-date checkout of master, in a
# terminal. How a release goes: Anichron.Tools.Releasing.Wizard
# (src/Anichron.Tools), run by scripts/tools.sh.
#
# Needs git, gh signed in as a repository admin, docker, curl, jq, yq, openssl and a
# key of .github/release-signers.
#
# Exit: 0 released, or stopped by the maintainer; 1 the release can't go on, the
# reason on stderr, or the tool did not build; 2 usage; a signal's code
# (scripts/tools.sh).
set -euo pipefail

case "${1:-}" in
  -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
esac

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
exec "$here/tools.sh" release-wizard "$@"
