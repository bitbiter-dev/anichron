# Definition of Done

What a PR must meet before it lands. Each row is a trigger, what it obliges the PR to check, and a pointer to the rule that decides it; the rule itself is never restated here, so a row is read with its rule. Rows that apply only after the merge stay in CLAUDE.md, "Landing work".

## How it is checked

1. **The author** walks the rows before pushing, and writes `## Done` in the PR body: every triggered row, as `done` or `n/a because <a fact checkable in the diff>` (a **waiver**).
2. **The `dod-reviewer`** (`.claude/agents/dod-reviewer.md`) gets only the PR number and returns the `## Done` block, which replaces the author's verbatim.
3. **`scripts/land.sh`** refuses the PR until the block is clean and was reviewed at a commit followed only by merges that match git's own (its header).

**Overturning a verdict:**

1. **Fix** the problem.
2. **Rebut:** send the same reviewer one rebuttal with evidence. A verdict that still stands goes to the maintainer as a PR comment (the row, the verdict and the rebuttal), and the PR does not land unless it is fixed or ruled on.
3. **Ruling:** the maintainer rules on that verdict. The agent records the ruling as a `## Ruling` PR comment and runs the `dod-reviewer` again.

**A `## Ruling` comment:**

- One table row per row it rules on, as below; the ruling in the maintainer's words.
- Covers only the rows it names, on this PR. A later PR is reviewed against the rule as written.
- `rule wrong`: the agent opens or does the rule-change PR.
- Only an agent writes one, recording a ruling the maintainer gave in that session, as with a `## Decision` (`.claude/docs/design-process.md`). Never on its own initiative, never in words the maintainer didn't give. The account is shared, so nothing checks who wrote it.

```markdown
## Ruling

| Row | Ruling | Scope |
|---|---|---|
| ui-hands-on-checks | <the maintainer's words> | one-off |
| first-caller | <the maintainer's words> | rule wrong |
```

**Kind:** `diff` when the diff alone decides it; `judgement` when the reviewer weighs it against the rule. What each kind's verdict cites: `.claude/agents/dod-reviewer.md`, "Verdicts and the block".

## PR shape

- **Title:** `type(scope): … (#N)`, the issue numbers in the brackets.
- **Body:** starts `Closes #N.`, then `## Summary`, then `## Done`.
- **No issue:** the title drops `(#N)` and the body drops the `Closes` line. `## Summary` and `## Done` stay, and the `dod-reviewer` still runs.

## `## Done`

The author writes the table with Verdict and Evidence empty and no `Reviewed at` line. The reviewer returns it whole:

```markdown
## Done

Reviewed at 0123456789abcdef0123456789abcdef01234567.

| Row | Verdict | Claim | Evidence |
|---|---|---|---|
| pr-shape | DONE | done | title and body as shown |
| ui-hands-on-checks | DONE | n/a because the diff touches no file under src/Anichron.UI/ | `gh pr diff --name-only` lists no UI file |
```

- **Verdicts:** `DONE`, `MISSING` or `WAIVER REJECTED`. A waiver that holds reads `DONE`, its claim beside it. A ruled row reads `DONE`, its evidence the `## Ruling` comment's link.
- **Rows listed:** every row the author claimed, and every triggered row the author left out (claim `—`).
- **Column order is fixed:** `land.sh` reads the second column, and the reviewer returns this section's block.

## Rows

### PR

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| pr-shape | Every PR | Title, body and `## Done` as the PR shape section says | "PR shape" above | diff |
| design-note-approved | The change hits a design-note trigger | The issue's design note or ADR | `.claude/docs/design-process.md`, "When a design note is needed" and "Approving" | judgement |
| first-caller | Adds a building block (type, interface, component, store method, endpoint) | The block's first caller | `.claude/docs/design-process.md`, "What every issue carries"; CLAUDE.md, "Engineering process" | judgement |
| objection-not-workaround | The diff departs from the issue's requirement or design note | How the departure is raised | `.claude/docs/design-process.md`, "Objection" | judgement |
| adr-for-decision | Makes a decision the maintainer settled in a grilling | The decision's ADR | `.claude/docs/design-process.md`, "After grilling" | judgement |

### Tests

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| postgres-only-code | Adds or changes a member that needs real PostgreSQL | Its integration test, suppression and ADR 0005 row | CLAUDE.md, "Unit or integration?" and "Surviving mutants" item 5; ADR 0005, "Members that need real PostgreSQL" | judgement |
| unit-not-integration | Adds an integration test | Why the test is an integration test | CLAUDE.md, "Unit or integration?" | judgement |
| no-stand-in-db | Adds a test on SQLite or another substitute engine | The engine the test runs on | CLAUDE.md, "Surviving mutants" item 5; ADR 0005, "Members that need real PostgreSQL" | diff |
| shared-test-infra | Adds a test helper for something `Anichron.Testing` provides | The helper, against `Anichron.Testing` | CLAUDE.md, "Shared test infrastructure" | diff |
| no-real-time-waits | Adds a test with `Task.Delay`, a real timeout or a possibly hanging `await` | Each wait, and each delegate or substitute used in a loop | CLAUDE.md, "Shared test infrastructure", "Time" | diff |
| recurring-work | Adds recurring background work | How the work recurs | CLAUDE.md, "Shared test infrastructure", "Time" | diff |
| fresh-model | Adds a test asserting on the EF model | How the test builds the model | CLAUDE.md, "Shared test infrastructure", "EF" | diff |
| stable-mutant-tests | Adds code or a test of a kind whose mutants flip between runs | How the code or test is written | CLAUDE.md, "Mutants that flip between runs" | diff |

### Mutation

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| adr-0005-row | Adds a backend `// Stryker disable once <Mutator>` | The directive and its ADR 0005 row | CLAUDE.md, "Surviving mutants" item 4; ADR 0005, "Individual sites" | diff |
| adr-0014-row | Adds a UI `// Stryker disable` | The suppression's ADR 0014 row | ADR 0014, "Individual sites" | diff |
| equivalent-only | Adds any Stryker suppression | The suppressed mutant's proof | CLAUDE.md, "Surviving mutants: test first" | judgement |
| file-exclusion | Adds a path to `mutate` in `src/stryker-config.json` | The excluded path and its ADR 0005 row | ADR 0005, "The rule" and "Files" | judgement |
| ui-scope-entry | Changes `mutate` in `src/Anichron.UI/stryker.config.json` | The entry's ADR 0014 row | ADR 0014, "Scope" | diff |
| new-project-mutation | Adds a non-test project | The project's mutation setup | ADR 0010, "Consequences"; `docs/mutation-testing.md`, "The scoped local run"; ADR 0005, "Files" | diff |

### Data

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| schema-sql | Changes the EF model, Fluent config or a migration | `docs/schema.sql` | ADR 0004, "Decision" and "Consequences"; `scripts/derive-db-docs.sh` header | diff |
| column-rationale | Adds a column or table | Where the column's, table's and index's reasons are written | `docs/architecture/data-model.md` intro; ADR 0004, "Consequences" | diff |
| entity-documented | Adds an entity | The entity's configuration and its documentation | `docs/architecture/data-model.md`, "Entities" | diff |
| nodatime | Adds a date or time to the domain | The type of each date and time | `docs/architecture/data-model.md`, "Decisions" | diff |
| beta-data-promise | Adds a migration, once `v1.0.0-beta.1` exists | What the PR says about its data | ADR 0022, "Decision" and "Consequences" | judgement |
| result-field-rename | Renames a field of a `WorkResult` record | The stored `Result` JSON | `docs/architecture/work-queue.md`, "Adding a kind" step 2 | diff |

### Backend

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| work-kind | Adds a `WorkKind` value | The kind's steps | `docs/architecture/work-queue.md`, "Adding a kind" | diff |
| handler-contract | Adds or changes a work handler | The handler, against the contract | `docs/architecture/work-queue.md`, "Adding a kind" (handler contract); ADR 0008 | judgement |
| work-items-writes | Writes `WorkItems` outside `IWorkQueue`, or raw SQL naming the table | The writer, and any raw SQL | CLAUDE.md, "Write ownership", "Work items" | judgement |
| write-ownership | Adds a write to a table from the API or the Worker | Which host writes, and through what | CLAUDE.md, "Write ownership is split by domain" | judgement |
| media-visibility | Adds or changes a media read | The read's visibility filter, its related data and its not-visible answer | CLAUDE.md, "Multi-User Design"; `docs/architecture/media-reads.md` | judgement |
| admin-no-media | Adds an admin route or view touching media | What the route or view exposes | CLAUDE.md, "Multi-User Design" | judgement |
| asset-list-selection | Adds a media list view, media field or proxy type | Where the view, field or proxy type goes | `docs/architecture/media-reads.md`, "Asset lists" | judgement |
| file-store-read | The API reads a new kind of file | How the API reads the file | ADR 0007, "Consequences"; CLAUDE.md, "Storage Layout" | judgement |
| ingestion-outcome | Adds an ingestion outcome | The outcome's path through ingestion | `docs/architecture/ingestion.md`, "One item, step by step" | judgement |
| media-cookie-route | Lets another route accept the `media_token` cookie | Whether ADR 0013 is revisited in this PR | ADR 0013, "Consequences" | diff |
| worker-native-packages | Adds a native library dependency to the Worker | The Worker Dockerfile | CLAUDE.md, "Infrastructure", "Images"; ADR 0009, ADR 0016 | judgement |
| arch-rule | Makes a decision checkable on types or dependencies | The architecture rule and how the PR shows it | `.claude/docs/design-process.md`, "Adding an architecture rule" | judgement |
| arch-exception | Adds an `architecture-exceptions.json` entry | The entry's fields | `.claude/docs/design-process.md`, "Adding an architecture rule" | diff |

### API contract

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| openapi-regenerated | Changes a route, request, response, DTO or an `ErrorCodes` constant | The OpenAPI document and the UI client | CLAUDE.md, "The UI (`src/Anichron.UI`)"; `scripts/derive-openapi.sh` header | diff |
| route-declares-responses | Adds or changes a route | The route's responses and requirements | CLAUDE.md, "API surface" | diff |
| problem-details | Adds an API error | The error's shape and code | CLAUDE.md, "API surface"; `ApiDocumentTests` | diff |
| ui-limits-from-document | The UI obeys a server limit | Where the UI reads the limit | CLAUDE.md, "The UI (`src/Anichron.UI`)" | diff |
| user-setting | Adds a per-user setting | Where the setting is stored, written and announced | CLAUDE.md, "Write ownership" and "Tabs"; `docs/architecture/data-model.md`, "Entities" | judgement |

### UI

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| ui-hands-on-checks | Changes UI behaviour | Its checks in `tools/hands-on/checks.json` | `tools/hands-on/README.md`, the `checks.json` paragraph and its check-field list | judgement |
| ui-strings-catalog | Adds a user-facing string | Where the string lives and how it is read | CLAUDE.md, "Logic in `.ts`, views in `.tsx`" | diff |
| ui-error-messages | A screen shows a server or validation failure | How the messages are keyed | CLAUDE.md, "The UI"; `docs/architecture/ui-api.md`, "Failures" | judgement |
| ui-logic-in-ts | Adds branching, computed values, timers or hooks without JSX | Where the logic lives | CLAUDE.md, "Logic in `.ts`, views in `.tsx`"; ADR 0014, "Consequences" | judgement |
| ui-data-calls | Adds a call to the API | Where the call lives and is made | `docs/architecture/ui-api.md`, "Where calls live" and "Data calls" | diff |
| ui-test-seam | Adds or changes UI behaviour | The behaviour's tests | CLAUDE.md, "Tests." (UI) | judgement |
| ui-test-hygiene | Adds a UI test | The test's timers and the state it leaves | CLAUDE.md, "Tests." (UI) | diff |
| eslint-guard-pinned | Adds or changes an ESLint guard or exemption | Its pin in `lint/guards.test.ts` | CLAUDE.md, "Layout" (UI) | diff |
| bundle-limit-raised | Raises a limit in `.size-limit.js` | The PR's reason | CLAUDE.md, "CI" (UI) | diff |
| semantic-token | Adds a new kind of colour | The colour's token | `docs/architecture/ui-design-system.md`, "Tokens"; ADR 0018 | diff |
| react-aria-controls | Adds an interactive control | What the control is built on | ADR 0018, "Decision"; `docs/architecture/ui-design-system.md`, "Stack" | diff |
| base-component | Adds a base component in `src/shared/ui/` | The component's first caller and design-page entry | `docs/architecture/ui-design-system.md`, "Base components" and "Reviewing the look" | diff |
| look-confirmed | Changes a look the design page shows, a new base component included | The maintainer's current `## Look` PR comment | `docs/architecture/ui-design-system.md`, "Reviewing the look" | judgement |
| ui-language | Adds a UI language | The language's registration | `docs/architecture/ui-design-system.md`, "Stack" | diff |
| permissions-policy | A feature needs a browser permission | The PR's change to `Permissions-Policy` | `docs/architecture/ui-serving.md`, "Security headers" | judgement |
| sw-fallback-rule | Changes the server's fallback rule or `src/app/app-shell.ts` routing | The other half of the pair | `docs/architecture/ui-serving.md`, "Service worker" | diff |
| browser-floor | Suppresses a `compat` lint, changes the UI's browserslist query or changes `lib` in `tsconfig.app.json` | Why the feature is needed and which alternatives were compared | `.claude/docs/design-process.md`, "The browser floor"; ADR 0027 | judgement |
| home-screen-icons | Changes the app icon | The Home Screen files | `docs/architecture/ui-serving.md`, "The Home Screen files" | diff |
| readme-screenshots | Changes what a README screenshot shows (Home, story viewer, Settings: layout, colour, type, copy) | The images regenerated by the script | `scripts/readme-screenshots.sh` header | judgement |
| readme-highlights | Ships, removes or renames a user-visible feature | README Highlights or Planned | `README.md`, "Highlights" and "Planned" | judgement |

### Docs

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| area-doc-corrected | Changes code in an area with a `docs/architecture/*.md` | That doc's now-wrong lines | CLAUDE.md, "Feature references" | judgement |
| docs-corrected | Makes a line in CLAUDE.md, `docs/` or `.claude/docs/` wrong (config, env vars, commands, paths) | The now-wrong line | CLAUDE.md, "Docs" | judgement |
| docs-outline | Edits CLAUDE.md, `docs/` or `.claude/docs/` | Each edited line's content | CLAUDE.md, "Docs" | diff |
| adr-shape | Adds or edits an ADR | The ADR's sections and what they state | CLAUDE.md, "Docs" | diff |
| testbed-case | Adds or changes a media feature that depends on the files | Its testbed case | `.claude/docs/design-process.md`, "What every issue carries"; `tools/media/README.md`, "The testbed" | judgement |
| xml-doc-comments | Adds an XML doc comment | What the comment adds | CLAUDE.md, "Conventions" | judgement |

### Dependencies

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| lock-files | Bumps or adds a NuGet package | Every changed `packages.lock.json` | CLAUDE.md, "Conventions", "Lock files" | diff |
| dotnet-ef-with-ef-core | Bumps `Microsoft.EntityFrameworkCore` | `dotnet-ef` in `.config/dotnet-tools.json` | CLAUDE.md, "Testing" (pre-commit); `scripts/tool-versions.sh` header | diff |
| node-pins-together | Changes the Node version | Every Node pin and the lock file | ADR 0024, "Decision" | diff |
| no-rule-suppression | Adds a suppression of a compiler, analyzer or lint rule | The suppression and the code it hides | CLAUDE.md, "Conventions" | diff |

### CI and scripts

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| lfs-binary-type | Adds a binary of a new file type | The new type's `.gitattributes` pattern | CLAUDE.md, "Testing" (pre-commit); `scripts/lfs-pointers.sh` header | diff |
| gate-needs | Adds a CI job that must pass | Where the job is required | CLAUDE.md, "Infrastructure", "Branch protection" | diff |
| hands-on-checks-valid | Edits `tools/hands-on/checks.json` | Each edited check | `tools/hands-on/README.md`, the check-field list | diff |
