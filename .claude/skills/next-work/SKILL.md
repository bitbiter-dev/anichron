---
name: next-work
description: Next work from the issue tracker, as three ranked lists of 5. Ready to implement, needs an agent's design note, or needs a grilling session with the maintainer. Use when asked what to work on next, which issues are ready, or what needs design or a decision.
---

A read-only report. The skill changes no label, comment or issue: what to do with the lists is the maintainer's call.

## 1. Fetch

Run `scripts/next-work.sh`. It prints one JSON object with every open issue and milestone; its header says what each field means. That one call is the whole fetch. Run `gh issue view <n> --comments` only for an issue whose bucket the JSON can't settle (a body cut at 2000 characters, or a needs-triage issue whose requirement is ambiguous), and for at most 5 issues.

## 2. Pre-empt

An open issue titled "Full run failed" or "Architecture review due" goes above the three lists, as CLAUDE.md's "What to work on next" orders.

## 3. Classify

Each issue goes into exactly one bucket. A state label decides first. For a needs-triage issue, decide from its body against `.claude/docs/design-process.md`, "When a design note is needed".

- **Skip:** `ready-for-human`, `needs-info`, `wontfix`, or `deferred`.
- **Grilling:** any of these. `needs-decision` beats every other state label.
  - `needs-decision`;
  - `design_note.decision_needed` set, or `design_note.hard_to_reverse` true, without `decided_after_note`;
  - `open_objection`;
  - needs-triage, where the requirement has gaps or its scope would have to be inferred (design-process.md, "Requirements come from conversation");
  - an epic's parent issue, which the milestone description says is grilled before it is cut into tickets.
- **Design:** any of these.
  - `needs-design` with no note, or a note neither approved nor needing the maintainer;
  - needs-triage with a clear requirement where a design trigger applies.

  An issue with an unapproved, maintainer-free note needs only the approval pass (design-process.md, "Approving"). Say so in its reason.
- **Ready:** `ready-for-agent` with `readiness_ok`, `blocked_by` 0, no `has_open_pr` and no assignee.
- **Also noted:** everything that fits none of the above but deserves a line:
  - `ready-for-agent` failing readiness;
  - `ready-for-agent` that is blocked;
  - `multiple_state_labels`;
  - **triage-only** issues: needs-triage with a clear requirement and no design trigger, which triage could move straight to `ready-for-agent`.

When torn between Design and Grilling, choose Grilling: an agent that designs on a guessed requirement wastes a design and a review.

## 4. Rank

Within each bucket:

1. Release label: `v1.0`, then `post-1.0`, then neither.
2. The issue's position in its milestone description's order. Entries marked done don't count, and an issue missing from the order comes after the listed ones.
3. Higher `blocking` first.
4. Lower number first.

## 5. Report

```markdown
## Ready to implement
1. #n Title (milestone): why it's next

## Needs a design (agent writes the note, a subagent reviews it)
1. #n Title (milestone): the design trigger

## Needs grilling with the maintainer
1. #n Title (milestone): the open question

**Also noted:** #n fails readiness (missing First caller); #n blocked by 1; …
```

Five per list. A list with fewer candidates says how many there are; it isn't padded from another bucket. Every reason is one line and names its evidence: the label, the flag, or the line of the body.
