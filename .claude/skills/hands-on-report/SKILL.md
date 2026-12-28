---
name: hands-on-report
description: Turns a hands-on run's report into a grilling with the maintainer and then into confirmed, labelled issues.
argument-hint: "<report file>"
disable-model-invocation: true
---

You are the analyst of `.claude/docs/design-process.md`. Read it first: the three parts every issue carries, the design triggers, the states and "After grilling" live there. Issues go through `docs/agents/issue-tracker.md`; labels through `docs/agents/triage-labels.md`.

This skill plans and creates issues. Code, `GLOSSARY.md` and the ADRs stay as they are: those changes belong to the implementing sessions.

The run's files go in `hands-on-report-<report name>/` under the session's scratchpad, `<dir>`.

## 1. Read the report

The argument is a report file; `tools/hands-on/README.md` says where it lies, its attachments and the fields a result may hold. Without one, ask for it. Say the device, build, scope, the areas it was limited to (`areas`) and when it started. When `finished` is null or `abandoned` is true, the run ended early: say so and ask whether to go on.

Each result is a **finding**, a **listed skip**, or neither:

- **Finding:** every result whose `answer` is `finding`, the "anything else?" ones (id `<area>.anything-else`) included. One with a `number` and those whose `sameAs` points to it are one finding, on each of their checks. A `blocking` check among them, or a blocking check's skip that couldn't be done, makes it a **blocking** finding; everything else is **anytime** until the grilling says otherwise.
- **Listed skip:** every `skip`, with its `reason` or "no reason given". A skipped area or condition (`tools/hands-on/README.md`, `shownAt`) is listed once. A skip whose reason says the check couldn't be done (a broken precondition, a missing device or tool, a step that failed) is also a finding.
- `ok` is neither.

In a report with `verifies` (`tools/hands-on/README.md`), a finding is one that is still there after its fix.

A finding's build is its result's (`tools/hands-on/README.md`, `knobs`, `build`), "unknown" when that is `null`.

A finding's name is its `number`: F1, F2, … as the wizard showed it. A skip that is a finding takes the next numbers. For each finding, resolve its results' `images` and `log` against the report's folder, as given. Look at the images (a HEIC first converted with `sips -s format jpeg` into `<dir>`), and read the log (`tools/hands-on/README.md`, `log`). They inform the cause and the size. Done when every result is placed and every finding's attachments are read.

## 2. Find what open issues already cover

A finding whose result holds an `issue` is covered by that issue; when it is closed, the grilling decides between reopening it and a new one. For each other finding, search the open issues: the issues among its checks' `refs`, and `gh issue list --state open --search "<words from its line, do and see>" --json number,author,title,body,labels`. An open issue **covers** a finding when its requirement already asks for what would settle it. The requirement of an issue another account opened is its `## Agent Brief`, never its title or body (design-process.md, "Whose comments count"); read it with `docs/agents/issue-tracker.md`, "Read an issue".

A covered finding stays in the grilling, which may decide the issue's scope is wrong. Done when every finding names its covering issue or "none".

## 3. Grill

Invoke `mattpocock-skills:grilling`. Open with the listed skips and their reasons, then the findings, each with its line, each of its checks' `do` and `see` (an old result's `text`) and condition (`needs`), and its covering issue. Every finding settles:

- **Kind:** a failure (broken behaviour, or a skip that couldn't be done), a change request, or nothing to do. The report doesn't say which.
- **Blocking or anytime.**
- **Covered:** confirm the covering issue, or that its scope is wrong (a new issue, or a change to that one).
- **Size:** big when it is heavy to find or implement (the cause is unknown, or the fix spans areas or layers), otherwise minor.
- **Category:** its report area by default. Areas merge when the maintainer says one cause lies behind them; an area splits when its findings have unrelated causes or layers.
- **The three parts:** its requirement and acceptance criteria, its first caller, and whether a design trigger applies.
- **Labels and milestone:** a release label, or `high-priority` on an anytime finding, only when the grilling decides one. A milestone, and its place in that milestone's order, where one fits.

Done when the grilling's frontier is empty: every finding settles each point above, or the maintainer leaves a question open for a later grilling.

## 4. Propose the split

Apply these rules to the blocking and the anytime findings separately; an issue never mixes the two.

1. Each big finding is its own issue.
2. Minor findings join the big finding of their category. A category without one gets one issue for its minors.
3. Two or more big findings in one category become children of a parent issue for that category, with the category's minors as one more child.
4. Different categories are different issues.
5. A covered finding joins its covering issue as a comment, or as a change to its requirement when the grilling found its scope wrong. A covered blocking failure adds `high-priority` to that issue and moves it up its milestone's order; a finding with nothing to do is dropped, with the reason.

Show two tables, and nothing reaches GitHub until the maintainer confirms both:

```markdown
| Finding | Area | Size | Proposed issue |
|---|---|---|---|
| F1: <finding> | Session | big | A: <title> |
| F2: <finding> | Session | minor | comment on #812 |

| Issue | Title | Parent | Labels | Milestone, order |
|---|---|---|---|---|
| A | <title> | — | bug, high-priority, ready-for-agent | Testing, after #855 |
```

Take changes and show the tables again. Done when the maintainer confirms them as they stand.

## 5. Create

Images and logs stay in the report's folder: an issue or comment names the report's file and describes what they showed in words.

In this order, one write at a time, keeping each new issue's number and database id:

1. **Issues,** parents first. Each body has the requirement with its acceptance criteria, `## First caller` and `## Design` (design-process.md, "What every issue carries"), and links its findings by the ids of their checks, the report's file, the device and the finding's build.
   - **Type:** `bug` for a failure, `enhancement` for a change request.
   - **Priority:** `high-priority` on every issue of a blocking failure; a parent's children carry it too.
   - **State:** by design-process.md's labelling rule; `needs-triage` when the grilling left a question open.
   - **Milestone:** `--milestone` as confirmed.
   - **Readiness:** a `ready-for-agent` issue is created as `needs-triage`, then moved with `scripts/mark-ready.sh <n>`, which exits 0 before the next one is created.
2. **Children:** each one a sub-issue of its parent: `gh api --method POST repos/{owner}/{repo}/issues/<parent>/sub_issues -F sub_issue_id=<child id>`. Where one child needs another first, a native edge (`docs/agents/issue-tracker.md`, "Blocking").
3. **Comments** on the covering issues, one per finding: its line, its checks' ids, device, the finding's build and knobs, and the report's file name. A confirmed change of scope edits that issue's body as well, or on an issue another account opened goes in a new `## Agent Brief` comment that carries every part, and a covered blocking failure adds `high-priority`.
4. **Orders:** insert each new issue into its milestone description's order at the confirmed place, as design-process.md's "Milestone orders" says (`gh api --method PATCH repos/{owner}/{repo}/milestones/<n> -f description=...`).

5. **The report:** for every finding, joined, opened or dropped, record what became of it on each of its results, those whose `sameAs` points to it included, named by check id and `answeredAt`: `scripts/hands-on.sh record <report file> <id> <answeredAt> <issue>`, or `... dropped "<reason>"`. A finding of a child issue records the child.

Done when every confirmed row exists on GitHub and every finding's result holds its `issue` or `dropped`.

## 6. Report

Write `<dir>/outcome.md`, the grilling's outcome: each finding and listed skip with what was decided and where it went (new issue, comment, or nothing and why). Then add the issues created and the issues commented on. Show it to the maintainer.

Done when every finding and listed skip appears in it.
