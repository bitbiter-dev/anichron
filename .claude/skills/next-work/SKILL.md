---
name: next-work
description: Next work from the issue tracker, as three ranked lists of 5. Ready to implement, needs an agent's design note, or needs a grilling session with the maintainer. Use when asked what to work on next, which issues are ready, or what needs design or a decision.
---

A read-only report. The skill changes no label, comment or issue: what to do with the lists is the maintainer's call.

## 1. Fetch

Run `scripts/next-work.sh` into a file; its header says what each field means. Read it as a table first, and read bodies only for the issues you classify by hand:

```bash
scripts/next-work.sh >"$TMPDIR/next-work.json"
jq -r '.issues[] | [.number, (.labels | join(",")), .milestone, .blocked_by, .blocking, .open_children, .readiness_ok, .design_note, .open_objection] | @json' "$TMPDIR/next-work.json"
```

That one call is the whole fetch. Run `gh issue view <n> --json body,comments` only for an issue the JSON can't settle (a body cut at 2000 characters, or an ambiguous requirement), and for at most 5 issues.

## 2. Pre-empt

An open issue titled "Full run failed" or "Architecture review due" goes above the lists, as CLAUDE.md's "What to work on next" orders. If it has an open PR or an assignee, say it is in progress and name what finishes it.

## 3. Classify

Take the rules in order; the first that matches places the issue. For a needs-triage issue, judge from its body against `.claude/docs/design-process.md`, "When a design note is needed".

1. **Skip:** `ready-for-human`, `needs-info`, `wontfix`, or `deferred`. `deferred` wins over every state label.
2. **Parent:** an issue with `open_children` is never listed itself. Its children are the candidates, and a child's reason names the parent.
3. **Grilling:** any of
   - `needs-decision`;
   - `design_note.decision_needed` set, or `design_note.hard_to_reverse` true, without `decided_after_note`;
   - `open_objection`;
   - needs-triage, where the requirement has gaps or its scope would have to be inferred (design-process.md, "Requirements come from conversation").
4. **Design:** any of
   - `needs-design` with no note;
   - a note not yet approved: one needing nothing from the maintainer needs only the approval pass (design-process.md, "Approving"), and a decided one needs revising to the decision first;
   - needs-triage with a clear requirement where a design trigger applies.

   A blocked Design candidate can't be designed yet, so it goes to Also noted.
5. **Ready:** `ready-for-agent` with `readiness_ok`, `blocked_by` 0, no `has_open_pr` and no assignee.
6. **Also noted:**
   - `ready-for-agent` failing readiness, or blocked;
   - `multiple_state_labels`;
   - **triage-only**: needs-triage with a clear requirement and no design trigger, which triage could move straight to `ready-for-agent`.

When torn between Design and Grilling, choose Grilling: an agent that designs on a guessed requirement wastes a design and a review.

## 4. Rank

Within each bucket:

1. Release label: `v1.0`, then `post-1.0`, then neither.
2. **Order index**: where the issue first appears among the open issues its milestone description names, in text order (first = 1). Parenthesised and passing mentions count. Lower indices go first across all milestones, and an unnamed issue comes after every named one.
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

Five per list. A list with fewer candidates says how many there are; it isn't padded from another bucket. When the request names only some of the lists, report those and Also noted. Every reason is one line and names its evidence: the label, the flag, or the line of the body.
