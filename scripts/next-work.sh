#!/usr/bin/env bash
# Usage: scripts/next-work.sh [--release <label>]... [--milestone <title>]...
#                             [--table <name>]...
#
# Prints the /next-work report as markdown: the open issues, classified and
# ranked, in the tables .claude/skills/next-work/SKILL.md shows.
#
# High priority: every open `high-priority` issue, whatever the filters, ranked
# as below but without a release first. A parent is listed by its open
# children, an issue in progress says so with its evidence, and none of them is
# listed again below.
#
# Renovate's Dependency Dashboard (titled `Dependency Dashboard`, its author's
# login naming Renovate) is left out before anything else; every other issue,
# a bot's included, is classified as below.
#
# Classification, the first rule that matches:
#   skip      ready-for-human, needs-info, wontfix or `wayfinder:*`; in
#             progress (below)
#   idea      labelled `idea`: the Ideas table, the 5 lowest-numbered
#   parent    has open sub-issues: not listed, its children are
#   grilling  open questions, an open objection, or `needs-triage`
#   noted     no state label; more than one state label
#   design    `needs-design` without an approved latest note (blocked: noted)
#   ready     `ready-for-agent` passing readiness and not blocked (else noted)
# An issue with a release label goes to its table (Ready, Design, Grilling; at
# most 10 rows each, "None." when empty), one without to the No release label
# table. No release label and Ideas are left out when empty, unless named by
# --table.
#
# Rank: release, earliest first and none last; the order index, where the issue
# first appears among the open issues its own milestone's description names,
# none last; more issues blocked first; lower number first.
#
# --release and --milestone keep only issues with that label or milestone, in
# every table and in Also noted. --table names the tables printed: ready,
# design, grilling, no-release, ideas, noted (only Also noted). Also noted is
# always printed. Each filter may repeat; values of one filter are alternatives.
#
# In progress: an open PR that closes the issue or names it (a title ending
# `(#n)` or `(#n, #m)`, or a head branch `n-…`, `n-m-…` or `…/n-…`), a
# worktree of this repository on this machine on such a branch, or an
# assignee. A date opening a branch name (`2026-12-17-…`) names no issue.
#
# A release label is named as docs/agents/triage-labels.md, "Release labels",
# says. Readiness is scripts/issue-readiness.sh's, the state labels
# scripts/state-labels.sh's. Every label, sub-issue and comment of an issue is
# read. An issue's thread counts only for an issue that is not
# ready-for-agent: open questions are open until a later `## Decision`, an
# objection until a later `## Decision` or approval, and the latest design note
# is approved or decided by a later approval or `## Decision`.
#
# Exit 0: printed. Exit 1: gh, git, a script, or the tool's build failed.
# Exit 2: usage.
#
# The logic is Anichron.Tools.NextWork (src/Anichron.Tools), built by
# scripts/tools-build.sh.
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
tool=$("$here/tools-build.sh")
exec dotnet "$tool" next-work "$@"
