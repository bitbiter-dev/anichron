#!/usr/bin/env bash
# Sourced by the checks that run docs/self-hosting.md's own commands against
# another stack (upgrade-check.sh, worker-user-check.sh).

# doc_command <doc> <name>: the one bash block <doc> marks
# <!-- upgrade-check: <name> -->, without its list item's indent. Fails unless
# there is exactly one.
doc_command() {
  awk -v marker="<!-- upgrade-check: $2 -->" '
    inside && /^[[:space:]]*```[[:space:]]*$/ { inside = 0; next }
    inside { print substr($0, indent + 1); next }
    armed && /^[[:space:]]*```bash[[:space:]]*$/ { inside = 1; blocks++; match($0, /^[[:space:]]*/); indent = RLENGTH }
    { armed = 0; line = $0; gsub(/^[[:space:]]+|[[:space:]]+$/, "", line) }
    line == marker { markers++; armed = 1 }
    END { exit !(markers == 1 && blocks == 1) }' "$1"
}

# run_against <compose file> <override file> <command>: runs the command with
# those two files in place of src/docker-compose.yml.
run_against() {
  local shim='docker() {
  local arg args=()
  for arg in "$@"; do
    if [ "$arg" = src/docker-compose.yml ]; then
      args+=("$DOC_COMPOSE_FILE" -f "$DOC_OVERRIDE_FILE")
    else
      args+=("$arg")
    fi
  done
  command docker "${args[@]}"
}
'
  DOC_COMPOSE_FILE="$1" DOC_OVERRIDE_FILE="$2" bash -eu -o pipefail -c "$shim$3"
}
