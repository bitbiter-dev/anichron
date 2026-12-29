#!/usr/bin/env bash
# Usage: scripts/tools.sh <tool> [<argument>...]
#
# Runs <tool> of src/Anichron.Tools, from the build scripts/tools-build.sh finds
# or makes, in the caller's directory, with its exit code. The pid it passes is
# the tool's: exec keeps it.
#
# Exit 1: it did not build. Otherwise the tool's exit code; a signal that stops
# it exits 130 for Ctrl-C, 143 for TERM and 129 for HUP
# (Anichron.Tools.StopSignal).
set -euo pipefail

tool=$("$(dirname "${BASH_SOURCE[0]}")/tools-build.sh" $$)
exec dotnet "$tool" "$@"
