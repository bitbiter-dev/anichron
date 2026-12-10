---
name: next-work
description: Next work from the issue tracker, as ranked tables. Ready to implement, needs an agent's design note, or needs a grilling session with the maintainer, by release, then the issues without a release and a few ideas. Use when asked what to work on next, which issues are ready, or what needs design or a decision.
---

A read-only report. The skill changes no label, comment or issue: what to do with the lists is the maintainer's call.

## 1. Fetch

Run `scripts/next-work.sh` into a file; its header says what each field means. Read it as a table first, and read bodies only for the issues you classify by hand:

```bash
scripts/next-work.sh >"$TMPDIR/next-work.json"
jq -c '.issues[] | del(.body)' "$TMPDIR/next-work.json"
```

That one call is the whole fetch. Run `gh issue view <n> --json body,comments` only for an issue the JSON can't settle (a body ending in `[truncated]`, or an ambiguous requirement), and for at most 5 issues.

## 2. Pre-empt

Every open issue labelled `high-priority` goes above the tables, ranked as in step 4 but with a null `release_rank` first (the automated alarms carry no release label), whatever its release, milestone or title, unless step 3 would skip it (`docs/agents/triage-labels.md`, "Priority"). A parent among them is listed by its open children (step 3's parent rule). If its `in_progress` is not empty, say it is in progress, citing that evidence, and name what finishes it. Such an issue is not classified again below.

## 3. Classify

Take the rules in order; the first that matches places the issue. An issue with no state label counts as needs-triage. For a needs-triage issue, judge from its body against `.claude/docs/design-process.md`, "When a design note is needed".

1. **Skip:**
   - `ready-for-human`, `needs-info` or `wontfix`;
   - `in_progress` not empty: someone is on it, so it is neither listed nor noted.
2. **Idea:** labelled `idea`. It goes to the Ideas table only, whatever else it carries.
3. **Parent:** an issue with `open_children` is never listed itself. Its children are the candidates, and a child's reason names the parent.
4. **Grilling:** any of
   - `open_questions`: design sent questions back, none answered yet;
   - `open_objection`;
   - needs-triage, unless the requirement is clear and no design trigger applies (triage-only, below).
5. **Design:** any of
   - `needs-design` with no note;
   - a note not yet approved: with `decided_after_note` it needs revising to the decision first, otherwise only the review (design-process.md, "Approving").

   A blocked Design candidate can't be designed yet, so it goes to Also noted.
6. **Ready:** `ready-for-agent` with `readiness_ok` and `blocked_by` 0.
7. **Also noted:**
   - `ready-for-agent` failing readiness, or blocked;
   - `multiple_state_labels`;
   - **triage-only**: needs-triage with a clear requirement and no design trigger, which triage could move straight to `ready-for-agent`.

When torn between triage-only and Grilling, choose Grilling (design-process.md, "Requirements come from conversation").

## 4. Rank

Within each table:

1. `release_rank`, lower first; null after every number. The script derives it from the label names (`docs/agents/triage-labels.md`, "Release labels"), so the skill names no release.
2. **Order index**: where the issue first appears among the open issues its milestone description names, in text order (first = 1). Parenthesised and passing mentions count. Lower indices go first across all milestones, and an unnamed issue comes after every named one.
3. Higher `blocking` first.
4. Lower number first.

## 5. Report

```markdown
## Ready to implement
| # | Title | Description | Labels | Why |
|---|-------|-------------|--------|-----|
| #n | Title | what it delivers | alpha, enhancement | why it's next |

## Needs a design (`/design-issue <n>`)
| # | Title | Description | Labels | Why |
(Why: the design trigger)

## Needs grilling with the maintainer
| # | Title | Description | Labels | Why |
(Why: the open question)

## No release label
| # | Title | State | Description | Labels | Why |
(State: Ready, Design or Grilling, grouped in that order)

## Ideas
| # | Title | Description | Labels |

**Also noted:** #n fails readiness (missing First caller); #n blocked by 1; …
```

- **The first three tables** hold only issues with a `release_rank`, at most 10 rows each. A table with fewer says how many there are; it isn't padded from another.
- **No release label** holds every Ready, Design and Grilling candidate without one, however many.
- **Ideas** holds the 5 lowest-numbered.
- **Description** says what the issue delivers, in about 10 words. **Labels** lists every label but the state label. **Why** is one line and names its evidence: the label, the flag, the milestone, or the line of the body.
- When the request names only some of the tables, report those and Also noted.
