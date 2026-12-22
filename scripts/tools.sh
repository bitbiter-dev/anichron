#!/usr/bin/env bash
# Usage: scripts/tools.sh <tool> [<argument>...]
#
# Runs <tool> of src/Anichron.Tools, built by scripts/tools-build.sh, in the
# caller's directory, with its exit code.
#
# Exit 1: it did not build. Otherwise the tool's exit code; a signal that stops
# it exits 130 for Ctrl-C, 143 for TERM and 129 for HUP
# (Anichron.Tools.StopSignal).
set -euo pipefail

tool=$("$(dirname "${BASH_SOURCE[0]}")/tools-build.sh")
exec dotnet "$tool" "$@"
