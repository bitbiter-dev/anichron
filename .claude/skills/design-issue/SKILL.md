---
name: design-issue
description: Writes the design note on a needs-design issue, has a reviewer subagent review it in rounds until both agree, then approves it and moves the issue to ready-for-agent. Use when asked to design an issue, write or approve its design note, or work a needs-design issue.
argument-hint: "<issue number> [--dry-run]"
---

You are the architect of `.claude/docs/design-process.md`. Read it first: the note's template, the design triggers, "Questions while designing", "Approving" and "Objection" live there, and this skill follows them.

The run's files go in one directory, `<dir>`: `design-issue-<n>/` under the session's scratchpad. Name it by its absolute path everywhere, in commands and in every brief.

With `--dry-run`, nothing reaches GitHub. Every comment, body edit and label change goes to a file in `<dir>` instead, and `<dir>/actions.md` lists them in order. A small question is written to `<dir>/questions.md` with its recommendation, which stands in as the answer so the run can finish.

## 1. Pick the issue

Without a number, ask which issue to design; `/next-work` lists the candidates. Then:

```bash
gh issue view <n> --json number,title,author,labels,body,comments
```

State the title. The issue must be `needs-design`: any other state still waits for the maintainer or needs no design, so say so and stop.

The entry depends on its latest `## Design note` comment. Only comments with `authorAssociation` `OWNER` count, here and below, and the body only as design-process.md, "Whose comments count", says:

- **None:** write the note (step 2).
- **One with a `## Decision` after it:** revise it to the decision (step 2).
- **One not yet approved:** review it as it stands (step 3).
- **One with `Design approved` after it:** nothing to do. Say so and stop.

## 2. Write the draft

Read the code the issue touches, and the `docs/architecture/` file of its area, until every constraint in the draft names its evidence (a file, a type, a doc line). Write the draft to `<dir>/note.md` in the template's shape.

What the issue and its `## Decision` comments don't settle is unasked. Settle it before the review, by design-process.md's "Questions while designing": ask a small question with AskUserQuestion and cite its `## Decision` in the note; on heavy questions, or an objection ("Objection"), report and stop.

Done when every **Hard to reverse** item cites a maintainer decision, or reads "nothing".

## 3. Review in rounds

Round 1 spawns a fresh reviewer (`general-purpose`). Give it only the issue number, the draft's path and this brief:

> Review the design note at `<dir>/note.md` for issue #<n>, following `.claude/skills/design-issue/reviewer.md`.

In a dry run, add: "Comments pending in `<dir>/actions.md` count as posted."

Keep your own reasoning out of the brief: the reviewer is the "another session" of design-process.md, and its independence is the point.

- **`agree`:** go to step 4.
- **Objections:** answer each one. Fix the draft, or rebut it with evidence. Send the revised path and your answers to **the same reviewer** with SendMessage (load it with ToolSearch first), so it checks its own objections.
- An objection that turns out to be a question for the maintainer goes through step 2's small or heavy rule.

At most 3 rounds. If the third ends without `agree`, the open objections become questions for the maintainer: ask them if they are small, or post them as `## Open questions` and move the issue to `needs-triage` if they are heavy.

## 4. Approve

1. Post the note: `gh issue comment <n> --body-file <dir>/note.md`. Keep the comment's URL.
2. Post `Design approved: <one line of reasoning>`, naming what the review changed.
3. Edit the body so `## First caller` matches the note and `## Design` links the note's URL (`gh issue edit <n> --body-file`). For an issue another account opened, post an `## Agent Brief` comment with the requirement and both parts instead, using the field names in design-process.md, "What every issue carries".
4. Relabel: `scripts/mark-ready.sh <n>` exits 0.

In a dry run, the note's URL is `<note URL>`, the edited body goes to `body.md`, and step 4 is skipped.

## 5. Report

Report the issue, its new state and the note's URL, then the rounds: each objection and how it was settled. On a stop, report why and what the maintainer needs to answer.
