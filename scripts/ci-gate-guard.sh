#!/usr/bin/env bash
# Usage: scripts/ci-gate-guard.sh [workflow] (default .github/workflows/ci.yml)
#
# Fails when the gate drifts from the workflow's jobs.
#
# Every job that runs on a pull request is reached by the gate's needs, directly
# or as a job a gate need itself needs (whose result that job checks, as
# `mutation` checks its planner and projects). Not required are:
#   - a job whose job-level `if` tests github.event_name only for events other
#     than pull_request, with no `||`;
#   - a job that needs such a job, unless its `if` calls always(), cancelled()
#     or failure();
#   - the gate, and any job that needs it, directly or not;
#   - a job with job-level `continue-on-error: true`, the opt-out for a job
#     that reports without gating.
#
# The gate's --backend list matches the jobs that skip with the backend
# (scripts/ci-gate.sh, scripts/changed-areas.sh):
#   - every job in the gate's needs whose job-level `if` requires
#     needs.changes.outputs.backend == 'true' is passed to ci-gate.sh as --backend;
#   - every job passed as --backend has such an `if`;
#   - every job with such an `if` has `changes` in its needs, without which the
#     output reads as empty and the job never runs.
#
# Exit 0: all hold. Exit 1: violations, one per line on stdout. Exit 2: the
# workflow cannot be read or has no `gate` job.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
workflow="${1:-$here/../.github/workflows/ci.yml}"

if [ ! -r "$workflow" ]; then
  echo "cannot read $workflow" >&2
  exit 2
fi

# One line per job, `job <name> <backend-if> <off-pr-if> <status-if> <opted-out>
# <need>...` (each flag 0 or 1), and one per --backend argument in the gate
# job, `arg <name>`.
parsed=$(awk -v backend_if="needs\\.changes\\.outputs\\.backend == [\"']true[\"']" '
  function flush(   backend, off_pr, status) {
    if (job == "") return
    backend = cond ~ backend_if
    off_pr = cond ~ /github\.event_name (== ["\047](push|schedule|workflow_dispatch|release)["\047]|!= ["\047]pull_request["\047])/ \
      && cond !~ /== ["\047]pull_request["\047]/ && index(cond, "||") == 0
    status = cond ~ /(always|cancelled|failure)\(\)/
    print "job", job, backend, off_pr, status, opted_out, needs
  }
  /^jobs:/ { in_jobs = 1; next }
  in_jobs && /^[^ #]/ { in_jobs = 0 }
  !in_jobs { next }
  /^  [A-Za-z0-9_-]+:[ \t]*$/ {
    flush()
    job = $1; sub(/:$/, "", job)
    cond = ""; needs = ""; key = ""; opted_out = 0
    next
  }
  job == "" { next }
  /^    [A-Za-z0-9_-]+:/ {
    key = $1; sub(/:$/, "", key)
    if (key == "needs") {
      value = $0
      sub(/^    needs:[ \t]*/, "", value)
      gsub(/[][,]/, " ", value)
      needs = value
    }
    if (key == "if") cond = $0
    if (key == "continue-on-error" && $2 == "true") opted_out = 1
    if (job == "gate") gate_line($0)
    next
  }
  /^      / || /^[ \t]*$/ {
    if (key == "needs" && $1 == "-") needs = needs " " $2
    if (key == "if") cond = cond " " $0
    if (job == "gate") gate_line($0)
    next
  }
  function gate_line(line,   n, i, words) {
    n = split(line, words, /[ \t]+/)
    for (i = 1; i < n; i++) if (words[i] == "--backend") print "arg", words[i + 1]
  }
  END { flush() }
' "$workflow")

if ! grep -q '^job gate ' <<<"$parsed"; then
  echo "$workflow has no gate job" >&2
  exit 2
fi

gate_needs=$(awk '$1 == "job" && $2 == "gate" { for (i = 7; i <= NF; i++) print $i }' <<<"$parsed")
args=$(awk '$1 == "arg" { print $2 }' <<<"$parsed")
violations=()

while read -r _ name backend _ _ _ needs; do
  [ "$backend" = 1 ] || continue
  if ! tr ' ' '\n' <<<"$needs" | grep -x changes >/dev/null; then
    violations+=("job '$name' reads needs.changes.outputs.backend but does not need 'changes'")
  fi
  if grep -qx "$name" <<<"$gate_needs" && ! grep -qx "$name" <<<"$args"; then
    violations+=("job '$name' skips with the backend but the gate does not pass it as --backend")
  fi
done < <(grep '^job ' <<<"$parsed")

while read -r name; do
  [ -n "$name" ] || continue
  if ! grep -q "^job $name 1" <<<"$parsed"; then
    violations+=("the gate passes '$name' as --backend but its if does not require needs.changes.outputs.backend == 'true'")
  fi
done <<<"$args"

# Prints each job that runs on a pull request and must pass, yet the gate's
# needs do not reach.
unreached=$(awk '
  $1 != "job" { next }
  {
    name = $2; names[++count] = name
    off_pr[name] = $4; status[name] = $5; opted_out[name] = $6
    needs[name] = ""
    for (i = 7; i <= NF; i++) needs[name] = needs[name] " " $i
  }
  function needs_any(name, set,   n, i, list) {
    n = split(needs[name], list, " ")
    for (i = 1; i <= n; i++) if (list[i] in set) return 1
    return 0
  }
  END {
    after["gate"] = 1
    reached["gate"] = 1
    do {
      grown = 0
      for (i = 1; i <= count; i++) {
        name = names[i]
        if (!(name in after) && needs_any(name, after)) { after[name] = 1; grown = 1 }
        if (!(name in skipped) && (off_pr[name] || (!status[name] && needs_any(name, skipped)))) {
          skipped[name] = 1; grown = 1
        }
        if (name in reached) {
          n = split(needs[name], list, " ")
          for (j = 1; j <= n; j++) if (!(list[j] in reached)) { reached[list[j]] = 1; grown = 1 }
        }
      }
    } while (grown)
    for (i = 1; i <= count; i++) {
      name = names[i]
      if (!(name in reached) && !(name in after) && !(name in skipped) && !opted_out[name]) print name
    }
  }
' <<<"$parsed")

while read -r name; do
  [ -n "$name" ] || continue
  violations+=("job '$name' runs on pull requests but the gate's needs do not reach it; add it to the gate's needs, or set continue-on-error: true if it never gates")
done <<<"$unreached"

if [ "${#violations[@]}" -gt 0 ]; then
  printf '%s\n' "${violations[@]}"
  exit 1
fi
