# Definition of Done

What a PR must meet before it lands. Each row is a trigger, what it obliges the PR to check, and a pointer to the rule that decides it; the rule itself is never restated here. Rows that apply only after the merge stay in CLAUDE.md, "Landing work".

A row is gated only when all three hold: a miss is expensive to fix after the merge, no test, lint, architecture rule or guard catches it, and it needs judgement. Conventions are Standards (below).

## How it is checked

1. **The author** writes `## Done` in the PR body: the rows the author thinks the PR triggers, each claimed `done`. No row needs a reason for not applying.
2. **The `dod-reviewer`** (`.claude/agents/dod-reviewer.md`) runs once, last: after the code review's fixes and the mutation results, before `land.sh`. It gets only the PR number, gathers its context with `scripts/dod.sh context <pr>` and returns the `## Done` block, which replaces the author's verbatim. A PR has no mutation results for a weekly-only project (ADR 0028).
3. **After a fix commit or a hand-resolved merge** it runs again on the change since its `Reviewed at` sha, and carries the other verdicts (`Context` in `src/Anichron.Tools/Dod`). A clean merge needs no run.
4. **`scripts/dod.sh apply <pr>`** applies a `## Ruling` or a `## Look` to the block, with no reviewer run.
5. **`scripts/land.sh`** refuses the PR until the block is clean and was reviewed at a commit followed only by merges that match git's own (`Anichron.Tools.Land.Lander`).

**Overturning a verdict:**

1. **Fix** the problem.
2. **Rebut:** send the same reviewer one rebuttal with evidence. A verdict that still stands goes to the maintainer as a PR comment (the row, the verdict and the rebuttal), and the PR does not land unless it is fixed or ruled on.
3. **Ruling:** the maintainer rules on that verdict. The agent records the ruling as a `## Ruling` PR comment and runs `scripts/dod.sh apply <pr>`.

**A `## Ruling` comment:**

- One table row per row it rules on, as below; the ruling in the maintainer's words.
- Covers only the rows it names, on this PR. A later PR is reviewed against the rule as written.
- `rule wrong`: the agent opens or does the rule-change PR.
- Only an agent writes one, recording a ruling the maintainer gave in that session, as with a `## Decision` (`.claude/docs/design-process.md`). Never on its own initiative, never in words the maintainer didn't give. Whose comments count: `.claude/docs/design-process.md`, "Whose comments count". Nothing checks which user of that account wrote one.

```markdown
## Ruling

| Row | Ruling | Scope |
|---|---|---|
| ui-behaviour-covered | <the maintainer's words> | one-off |
| first-caller | <the maintainer's words> | rule wrong |
```

**Kind:** `diff` when the diff alone decides it; `judgement` when the reviewer weighs it against the rule. What each kind's verdict cites: `.claude/agents/dod-reviewer.md`, "Verdicts and the block".

## PR shape

`land.sh` refuses a PR that breaks it (`Anichron.Tools.Land.PullRequestShape`).

- **Title:** `type(scope): … (#N)`, the issue numbers in the brackets.
- **Body:** starts `Closes #N.`, then `## Summary`, then `## Done`.
- **No issue:** the title drops `(#N)` and the body drops the `Closes` line. `## Summary` and `## Done` stay, and the `dod-reviewer` still runs.

`land.sh` doesn't read these two; the rows `batch-items` and `admitted-gap` do:

- **A batch PR** closes an issue of numbered items, such as a review's low findings. Its `## Summary` has a table with one row per item: the `path:line` that does it, "answered on the issue", or "done in #N".
- **A gap the body admits** (something left undone, unchecked or known wrong) names the issue that carries it, or has a `## Ruling`.

## `## Done`

The author writes the table with Verdict and Evidence empty and no `Reviewed at` line. The reviewer returns it whole:

```markdown
## Done

Reviewed at 0123456789abcdef0123456789abcdef01234567.

| Row | Verdict | Claim | Evidence |
|---|---|---|---|
| first-caller | DONE | done | `src/Anichron.API/Endpoints/Days.cs:42` calls the new `ISeenDayWriter` |
| area-doc-corrected | MISSING | — | `src/Anichron.Worker/Ingestion/Crawler.cs:88` changes the crawl order `ingestion.md` describes |
```

- **Verdicts:** `DONE` or `MISSING`. A ruled row reads `DONE`, its evidence the `## Ruling` comment's link.
- **Rows listed:** every row the author claimed, and every triggered row the author left out (claim `—`).
- **Carried rows:** a re-review keeps a verdict it did not decide again, its evidence pinned once with `@<sha7>` to the commit it was decided at.
- **Column order is fixed:** `land.sh` reads the second column, and the reviewer returns this section's block.

## Triggers

`.claude/docs/dod-triggers.json` maps each gated row to the changed paths and lines that trigger it, and `scripts/dod.sh context` prints the triggered rows with their rule sections. It errs on the side of too many, and the reviewer still adds a row it missed. Its format:

- `areas`: name → `paths` (regexes on changed paths) and `quiet` (paths that trigger nothing by themselves).
- `rows`: gated row id → `area`, and any of `always`, `inArea` (every path of its area), `paths`, `lines` (each a `pattern` on added or removed lines, optionally only in `paths`), and `look` (the one row the latest `## Look` decides).
- `linesIgnored`: paths whose lines no `lines` pattern reads.
- A path in no area triggers every gated row. A path that triggers none of its area's rows, and is not `quiet`, triggers them all. A gated row with no entry is always triggered. The table at the PR's base triggers too.

`scripts/dod.sh check` (CI's `Docs` job) fails when the rows, the table (one row marked `look` included), the Rule pointers and the `gate` area's scripts disagree (`Anichron.Tools.Dod.Check`).

## Rows

### Process

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| design-note-approved | The change hits a design-note trigger | The issue's approved design note, the maintainer's `## Decision` that settles it, or ADR | `.claude/docs/design-process.md`, "When a design note is needed" and "Approving" | judgement |
| first-caller | Adds a building block (type, interface, component, store method, endpoint) | The block's first caller | `.claude/docs/design-process.md`, "What every issue carries"; CLAUDE.md, "Engineering process" | judgement |
| objection-not-workaround | The diff departs from the issue's requirement or design note | How the departure is raised | `.claude/docs/design-process.md`, "Objection" | judgement |
| adr-for-decision | Makes a decision the maintainer settled in a grilling | The decision's ADR | `.claude/docs/design-process.md`, "After grilling" | judgement |
| browser-floor | Suppresses a `compat` lint, changes the UI's browserslist query or changes `lib` in `tsconfig.app.json` | Why the feature is needed and which alternatives were compared | `.claude/docs/design-process.md`, "The browser floor"; ADR 0027 | judgement |
| batch-items | Closes an issue of numbered items | Each item of the issue against its row in the body, and that no item is missing | `.claude/docs/definition-of-done.md`, "PR shape" | judgement |
| admitted-gap | The PR body admits a gap | Each admitted gap's issue or `## Ruling` | `.claude/docs/definition-of-done.md`, "PR shape" | judgement |

### Gate weakened

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| guard-weakened | Weakens a gate, takes a project out of the mutation of every PR, or changes the Definition of Done, its trigger table, the `Dod` tool, the `dod-reviewer`'s definition or its hook | Who asked for the weaker gate, and what fails in its place | `.claude/docs/design-process.md`, "Weakening a gate" | judgement |
| equivalent-only | Adds any Stryker suppression | The suppressed mutant's proof | CLAUDE.md, "Surviving mutants: test first" | judgement |
| no-rule-suppression | Adds a suppression of a compiler, analyzer or lint rule | The suppression and the code it hides | CLAUDE.md, "Conventions" | judgement |
| file-exclusion | Adds a path to `mutate` in `src/stryker-config.json` | Whether the excluded path is pure wiring | ADR 0005, "The rule" and "Files" | judgement |

### Data

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| postgres-only-code | Adds or changes a member that needs real PostgreSQL | Its integration test, suppression and ADR 0005 row | CLAUDE.md, "Unit or integration?" and "Surviving mutants" item 5; ADR 0005, "Members that need real PostgreSQL" | judgement |
| entity-documented | Adds an entity | The entity's configuration and its documentation | `docs/architecture/data-model.md`, "Entities" | diff |
| column-rationale | Adds a column or table | Where the column's, table's and index's reasons are written | `docs/architecture/data-model.md` intro; ADR 0004, "Consequences" | diff |
| beta-data-promise | Adds a migration, once `v1.0.0-beta.1` exists | What the PR says about its data | ADR 0022, "Decision" and "Consequences" | judgement |
| result-field-rename | Renames a field of a `WorkResult` record | The stored `Result` JSON | `docs/architecture/work-queue.md`, "Adding a kind" step 2 | diff |

### Backend

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| media-visibility | Adds or changes a media read | The read's visibility filter, its related data and its not-visible answer | CLAUDE.md, "Multi-User Design"; `docs/architecture/media-reads.md` | judgement |
| admin-no-media | Adds an admin route or view, or changes what one returns or shows | What the route or view exposes, against the ADR's lists | ADR 0033, "Decision" and "Consequences" | judgement |
| write-ownership | Adds a write to a table from the API or the Worker | Which host writes, and through what | CLAUDE.md, "Write ownership is split by domain" | judgement |
| work-items-writes | Writes `WorkItems` outside `IWorkQueue`, or raw SQL naming the table | The writer, and any raw SQL | CLAUDE.md, "Write ownership", "Work items" | judgement |
| lock-order | Takes a row lock, or calls `LockOrder` | Whether the write follows the lock order | `docs/architecture/work-queue.md`, "Stopping a storage config", "Lock order" | judgement |
| handler-contract | Adds a `WorkKind` value, or adds or changes a work handler | The kind's steps, and the handler against the contract | `docs/architecture/work-queue.md`, "Adding a kind"; ADR 0008 | judgement |
| file-store-read | The API reads a new kind of file | How the API reads the file | ADR 0007, "Consequences"; CLAUDE.md, "Storage Layout" | judgement |
| media-cookie-route | Lets another route accept the `media_token` cookie | Whether ADR 0013 is revisited in this PR | ADR 0013, "Consequences" | diff |
| ingestion-outcome | Adds an ingestion outcome | The outcome's path through ingestion | `docs/architecture/ingestion.md`, "One item, step by step" | judgement |
| worker-native-packages | Adds a native library dependency to the Worker | The Worker Dockerfile | CLAUDE.md, "Infrastructure", "Images"; ADR 0009, ADR 0016 | judgement |
| user-setting | Adds a per-user setting | Where the setting is stored, written and announced | CLAUDE.md, "Write ownership" and "Tabs"; `docs/architecture/data-model.md`, "Entities" | judgement |

### UI

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| permissions-policy | A feature needs a browser permission | The PR's change to `Permissions-Policy` | `docs/architecture/ui-serving.md`, "Security headers" | judgement |
| sw-fallback-rule | Changes the server's fallback rule or `src/app/app-shell.ts` routing | The other half of the pair | `docs/architecture/ui-serving.md`, "Service worker" | diff |
| look-confirmed | Changes a look the design page shows, a new base component included | The maintainer's current `## Look` PR comment | `docs/architecture/ui-design-system.md`, "Reviewing the look" | judgement |
| ui-behaviour-covered | Changes UI behaviour, or adds a hands-on check | What covers each changed behaviour and its feature's main path, and no added check for what a test can read | `tools/hands-on/README.md`, "A test or a check" | judgement |
| hands-on-outdated | Changes what a hands-on check looks at, in the UI or behind it | The number added to the `refs` of each such check, or that no check looks at the change | `tools/hands-on/README.md`, "An outdated answer" | judgement |

### Feature documentation

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| testbed-case | Adds or changes a media feature that depends on the files | Its testbed case | `.claude/docs/design-process.md`, "What every issue carries"; `tools/media/README.md`, "The testbed" | judgement |
| area-doc-corrected | Changes code in an area with a `docs/architecture/*.md` | That doc's now-wrong lines | CLAUDE.md, "Feature references" | judgement |
| docs-corrected | Makes a line in CLAUDE.md, `docs/` or `.claude/docs/` wrong (config, env vars, commands, paths), or adds or changes a file pointer in one | The now-wrong line, and that each such pointer names the file that holds what the line says | CLAUDE.md, "Docs" | judgement |
| readme-highlights | Ships, removes or renames a user-visible feature | README Highlights or Planned | `README.md`, "Highlights" and "Planned" | judgement |

## Standards

Not gating: the code review applies them as a standard (`.claude/docs/design-process.md`, "Skill by skill"), and its findings are fixed without blocking a merge. Neither the trigger table nor `scripts/dod.sh` reads them.

### Tests

| Id | Trigger | Obligation | Rule |
|---|---|---|---|
| unit-not-integration | Adds an integration test | Why the test is an integration test | CLAUDE.md, "Unit or integration?" |
| no-stand-in-db | Adds a test on SQLite or another substitute engine | The engine the test runs on | CLAUDE.md, "Surviving mutants" item 5; ADR 0005, "Members that need real PostgreSQL" |
| no-real-time-waits | Adds a test with `Task.Delay`, a real timeout or a possibly hanging `await` | Each wait, and each delegate or substitute used in a loop | CLAUDE.md, "Shared test infrastructure", "Time" |
| recurring-work | Adds recurring background work | How the work recurs | CLAUDE.md, "Shared test infrastructure", "Time" |
| fresh-model | Adds a test asserting on the EF model | How the test builds the model | CLAUDE.md, "Shared test infrastructure", "EF" |
| stable-mutant-tests | Adds code or a test of a kind whose mutants flip between runs | How the code or test is written | CLAUDE.md, "Mutants that flip between runs" |
| shared-test-infra | Adds a test helper for something `Anichron.Testing` provides | The helper, against `Anichron.Testing` | CLAUDE.md, "Shared test infrastructure" |
| arch-rule | Makes a decision checkable on types or dependencies | The architecture rule and how the PR shows it | `.claude/docs/design-process.md`, "Adding an architecture rule" |

### UI

| Id | Trigger | Obligation | Rule |
|---|---|---|---|
| ui-logic-in-ts | Adds branching, computed values, timers or hooks without JSX | Where the logic lives | CLAUDE.md, "Logic in `.ts`, views in `.tsx`"; ADR 0014, "Consequences" |
| ui-test-seam | Adds or changes UI behaviour | The behaviour's tests | CLAUDE.md, "Tests." (UI) |
| ui-test-hygiene | Adds a UI test | The test's timers and the state it leaves | CLAUDE.md, "Tests." (UI) |
| ui-error-messages | A screen shows a server or validation failure | How the messages are keyed | CLAUDE.md, "The UI"; `docs/architecture/ui-api.md`, "Failures" |
| ui-limits-from-document | The UI obeys a server limit | Where the UI reads the limit | CLAUDE.md, "The UI (`src/Anichron.UI`)" |
| semantic-token | Adds a new kind of colour | The colour's token | `docs/architecture/ui-design-system.md`, "Tokens"; ADR 0018 |
| base-component | Adds a base component in `src/shared/ui/` | The component's first caller and design-page entry | `docs/architecture/ui-design-system.md`, "Base components" and "Reviewing the look" |
| ui-language | Adds a UI language | The language's registration | `docs/architecture/ui-design-system.md`, "Stack" |
| home-screen-icons | Changes the app icon | The Home Screen files | `docs/architecture/ui-serving.md`, "The Home Screen files" |
| readme-screenshots | Changes what a README screenshot shows (Home, story viewer, Settings: layout, colour, type, copy) | The images regenerated by the script | `scripts/readme-screenshots.sh` header |

### Backend

| Id | Trigger | Obligation | Rule |
|---|---|---|---|
| asset-list-selection | Adds a media list view, media field or proxy type | Where the view, field or proxy type goes | `docs/architecture/media-reads.md`, "Asset lists" |

### Docs

| Id | Trigger | Obligation | Rule |
|---|---|---|---|
| docs-outline | Edits CLAUDE.md, `docs/` or `.claude/docs/` | Each edited line's content | CLAUDE.md, "Docs" |
| adr-shape | Adds or edits an ADR | The ADR's sections and what they state | CLAUDE.md, "Docs" |
| xml-doc-comments | Adds an XML doc comment | What the comment adds | CLAUDE.md, "Conventions" |
