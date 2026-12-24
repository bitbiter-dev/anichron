# Triage Labels

The skills speak in terms of five canonical triage roles. This file maps those roles to the actual label strings used in this repo's issue tracker.

| Label in mattpocock/skills | Label in our tracker | Meaning                                  |
| -------------------------- | -------------------- | ---------------------------------------- |
| `needs-triage`             | `needs-triage`       | Maintainer needs to evaluate this issue  |
| `needs-info`               | `needs-info`         | Waiting on reporter for more information |
| `ready-for-agent`          | `ready-for-agent`    | Fully specified, ready for an AFK agent  |
| `ready-for-human`          | `ready-for-human`    | Requires human implementation            |
| `wontfix`                  | `wontfix`            | Will not be actioned                     |

When a skill mentions a role (e.g. "apply the AFK-ready triage label"), use the corresponding label string from this table.

Edit the right-hand column to match whatever vocabulary you actually use.

## Repo-specific states

This repo adds one state between triage and `ready-for-agent`. The skills do not know it; `.claude/docs/design-process.md` says when to apply it, and moving into or out of it is a normal transition.

| Label            | Meaning                                                                      |
| ---------------- | ---------------------------------------------------------------------------- |
| `needs-design`   | Needs a design note before `ready-for-agent`                                 |

It counts as a state label like the five above: an issue carries exactly one state label, so moving to it replaces the previous one.

## Release labels

A release label names the phase an issue is worked in. Its issues must all be closed before the next phase's release:

| Label | Gates |
| --- | --- |
| `alpha` | `v1.0.0-beta.1` |
| `beta` | `v1.0.0` |
| `vX.Y` | the next minor or major release: `v1.0` gates `v1.1.0` |

`scripts/next-work.sh` ranks them in that order, so a new phase needs only a label named this way, and a closed one drops out when its last issue closes.

## Release records

`release-record` marks the issue that `scripts/release-wizard.sh` keeps one release's answers in. Only the wizard opens, edits and closes it, with no state label, release label or milestone, and `/next-work` leaves it out.

## Priority

`high-priority` marks work picked before everything else, whatever its release or milestone. `/next-work` lists these issues above its tables.

## Ideas

`idea` marks an issue logged for later, without a state label or milestone. Agents never pick it; `/next-work` lists a few for the maintainer.
