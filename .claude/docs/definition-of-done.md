# Definition of Done

What a PR must meet before it lands. Each row is a trigger, the obligation it brings, and a pointer to where the rule lives; the rule itself is never restated here. Rows that apply only after the merge stay in CLAUDE.md, "Landing work".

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

**Kind:** `diff` when the diff alone decides it; `judgement` when the reviewer weighs it.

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
| design-note-approved | The change hits a design-note trigger | Its issue links an approved design note or ADR | `.claude/docs/design-process.md`, "When a design note is needed" and "Approving" | judgement |
| first-caller | Adds a building block (type, interface, component, store method, endpoint) | Its first caller ships in the same PR, or a blocking issue link names it | `.claude/docs/design-process.md`, "What every issue carries"; CLAUDE.md, "Engineering process" | judgement |
| objection-not-workaround | The diff departs from the issue's requirement or design note | An `## Objection` on the issue or PR instead of a workaround | `.claude/docs/design-process.md`, "Objection" | judgement |
| adr-for-decision | Makes a decision the maintainer settled in a grilling | An ADR in `docs/adr/` when the `/domain-modeling` test holds | `.claude/docs/design-process.md`, "After grilling" | judgement |

### Tests

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| postgres-only-code | Adds or changes a member that needs real PostgreSQL | Its integration test, suppression and ADR 0005 row, as the rule says | CLAUDE.md, "Unit or integration?" and "Surviving mutants" item 5; ADR 0005, "Members that need real PostgreSQL" | judgement |
| unit-not-integration | Adds an integration test | Its behaviour needs real PostgreSQL or the ffmpeg check; everything else is unit, SQL shape via `ToQueryString()` | CLAUDE.md, "Unit or integration?" | judgement |
| no-stand-in-db | Adds a test on SQLite or another substitute engine | Removed; PostgreSQL-only code is tested on PostgreSQL | CLAUDE.md, "Surviving mutants" item 5; ADR 0005, "Members that need real PostgreSQL" | diff |
| shared-test-infra | Adds a test helper for something `Anichron.Testing` provides | Uses `Anichron.Testing`, no private copy | CLAUDE.md, "Shared test infrastructure" | diff |
| no-real-time-waits | Adds a test with `Task.Delay`, a real timeout or a possibly hanging `await` | Replaced by the fake clock; loop delegates yield and honour cancellation | CLAUDE.md, "Shared test infrastructure", "Time" | diff |
| recurring-work | Adds recurring background work | Goes through `RecurringWork` | CLAUDE.md, "Shared test infrastructure", "Time" | diff |
| fresh-model | Adds a test asserting on the EF model | Uses `freshModel: true` or `NpgsqlModel()` | CLAUDE.md, "Shared test infrastructure", "EF" | diff |
| stable-mutant-tests | Adds code or a test of a kind whose mutants flip between runs | Written the stable way the rule names | CLAUDE.md, "Mutants that flip between runs" | diff |

### Mutation

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| adr-0005-row | Adds a backend `// Stryker disable once <Mutator>` | Directive bare and narrow; a row naming the type, with the equivalence proof | ADR 0005, "Individual sites" | diff |
| adr-0014-row | Adds a UI `// Stryker disable` | A row naming the file and site, with its proof and why no rewrite removes it | ADR 0014, "Individual sites" | diff |
| equivalent-only | Adds any Stryker suppression | The mutant is proven equivalent and no rewrite removes the branch; "hard to test" is not equivalence | CLAUDE.md, "Surviving mutants: test first" | judgement |
| file-exclusion | Adds a path to `mutate` in `src/stryker-config.json` | File fits an ADR 0005 rule (no branching for wiring), listed by path, with a "Files" row | ADR 0005, "The rule" and "Files" | judgement |
| ui-scope-entry | Changes `mutate` in `src/Anichron.UI/stryker.config.json` | A row with its reason | ADR 0014, "Scope" | diff |
| new-project-mutation | Adds a non-test project | A `<Name>.Tests.Unit` project, or `IsMutationTarget` false plus `!**/<Name>/**` and an ADR 0005 row | ADR 0010, "Consequences"; `docs/mutation-testing.md`, "The scoped local run" | diff |

### Data

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| schema-sql | Changes the EF model, Fluent config or a migration | `scripts/derive-db-docs.sh` run, `docs/schema.sql` committed, never hand-edited | ADR 0004, "Decision" and "Consequences"; `scripts/derive-db-docs.sh` header | diff |
| column-rationale | Adds a column or table | Its why in `.HasComment(...)`; an index's why in a code comment in its configuration | `docs/architecture/data-model.md` intro; ADR 0004, "Consequences" | diff |
| entity-documented | Adds an entity | `<Entity>Configuration` in `Anichron.Core/Data/Configuration/`, Fluent only, and a row in the Entities table | `docs/architecture/data-model.md`, "Entities" | diff |
| nodatime | Adds a date or time to the domain | NodaTime type; `System.IO` `DateTime` converted at that boundary | `docs/architecture/data-model.md`, "Decisions" | diff |
| beta-data-promise | Adds a migration, once `v1.0.0-beta.1` exists | PR says which side of the line its data falls on; made data kept without manual steps | ADR 0022, "Decision" and "Consequences" | judgement |
| result-field-rename | Renames a field of a `WorkResult` record | A data migration for stored `Result` JSON | `docs/architecture/work-queue.md`, "Adding a kind" step 2 | diff |

### Backend

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| work-kind | Adds a `WorkKind` value | Every step of adding a kind | `docs/architecture/work-queue.md`, "Adding a kind" | diff |
| handler-contract | Adds or changes a work handler | Converges and is safe to repeat; running-item writes fenced by `(Id, Attempt)`; progress counts only | `docs/architecture/work-queue.md`, "Adding a kind" (handler contract); ADR 0008 | judgement |
| work-items-writes | Writes `WorkItems` outside `IWorkQueue`, or raw SQL naming the table | Only a writer the rule allows; raw SQL named for review | CLAUDE.md, "Write ownership", "Work items" | judgement |
| write-ownership | Adds a write to a table from the API or the Worker | The owning host writes it, through the named port or service | CLAUDE.md, "Write ownership is split by domain" | judgement |
| media-visibility | Adds or changes a media read | Through `MediaAssetVisibility.VisibleTo`; related data filtered; not visible is `404`, never `403` | CLAUDE.md, "Multi-User Design"; `docs/architecture/media-reads.md` | judgement |
| admin-no-media | Adds an admin route or view touching media | Counts only (`CountedForAdmin`), no media access | CLAUDE.md, "Multi-User Design" | judgement |
| asset-list-selection | Adds a media list view, media field or proxy type | A new `IAssetSelection`, no new reader method; fields go in `AssetMedia` | `docs/architecture/media-reads.md`, "Asset lists" | judgement |
| file-store-read | The API reads a new kind of file | A new `IProxyStore`/`IOriginalStore` method with its own tests | ADR 0007, "Consequences"; CLAUDE.md, "Storage Layout" | judgement |
| ingestion-outcome | Adds an ingestion outcome | Classifier branch, `FileOutcome` value, handler or writer; writes in the item's one save | `docs/architecture/ingestion.md`, "One item, step by step" | judgement |
| media-cookie-route | Lets another route accept the `media_token` cookie | ADR 0013 revisited, not its policy reused | ADR 0013, "Consequences" | diff |
| worker-native-packages | Adds a native library dependency to the Worker | Its packages in the Worker Dockerfile for both architectures | CLAUDE.md, "Infrastructure", "Images"; ADR 0009, ADR 0016 | judgement |
| arch-rule | Makes a decision checkable on types or dependencies | A rule in `ArchitectureRules.All`, violators fixed or excepted; PR shows it failing on a deliberate violation | `.claude/docs/design-process.md`, "Adding an architecture rule" | judgement |
| arch-exception | Adds an `architecture-exceptions.json` entry | Rule, type, an open issue that removes it, and the reason | `.claude/docs/design-process.md`, "Adding an architecture rule" | diff |

### API contract

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| openapi-regenerated | Changes a route, request, response, DTO or an `ErrorCodes` constant | The document and the UI client regenerated and committed, as the rule says | CLAUDE.md, "The UI (`src/Anichron.UI`)"; `scripts/derive-openapi.sh` header | diff |
| route-declares-responses | Adds or changes a route | Its responses declared and pinned in `ApiDocumentTests`; requirements through `RequireUser`, `RequireAdmin`, `RequireRateLimit` | CLAUDE.md, "API surface" | diff |
| problem-details | Adds an API error | Problem Details through `UseApiProblems`; its code listed in `ErrorCodes` | CLAUDE.md, "API surface"; `ApiDocumentTests` | diff |
| ui-limits-from-document | The UI obeys a server limit | Read from `generated/limits.ts` (`openapi/limits.ts`), never a literal | CLAUDE.md, "The UI (`src/Anichron.UI`)" | diff |
| user-setting | Adds a per-user setting | Stored, written and announced as the rules say | CLAUDE.md, "Write ownership" and "Tabs"; `docs/architecture/data-model.md`, "Entities" | judgement |

### UI

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| ui-hands-on-checks | Changes UI behaviour | Adds, updates or deletes its checks in `tools/hands-on/checks.json` | `tools/hands-on/README.md`, the `checks.json` paragraph and its check-field list | judgement |
| ui-strings-catalog | Adds a user-facing string | A key in `src/i18n/locales/en.json`, read through `t(...)` | CLAUDE.md, "Logic in `.ts`, views in `.tsx`" | diff |
| ui-error-messages | A screen shows a server or validation failure | Messages keyed by `ErrorCode` and `ValidationCode` | CLAUDE.md, "The UI"; `docs/architecture/ui-api.md`, "Failures" | judgement |
| ui-logic-in-ts | Adds branching, computed values, timers or hooks without JSX | They live in a `.ts` module, not the `.tsx` view | CLAUDE.md, "Logic in `.ts`, views in `.tsx`"; ADR 0014, "Consequences" | judgement |
| ui-data-calls | Adds a call to the API | Lives and is made where the rules say | `docs/architecture/ui-api.md`, "Where calls live" and "Data calls" | diff |
| ui-test-seam | Adds or changes UI behaviour | A seam 2 test (`renderApp`) asserting what the user sees plus axe; seam 3 only for an unkillable mutant | CLAUDE.md, "Tests." (UI) | judgement |
| ui-test-hygiene | Adds a UI test | Fake timers, no state left behind | CLAUDE.md, "Tests." (UI) | diff |
| eslint-guard-pinned | Adds or changes an ESLint guard or exemption | Pinned in `lint/guards.test.ts` | CLAUDE.md, "Layout" (UI) | diff |
| bundle-limit-raised | Raises a limit in `.size-limit.js` | PR says why | CLAUDE.md, "CI" (UI) | diff |
| semantic-token | Adds a new kind of colour | A semantic token with a value for each theme; no raw scale read | `docs/architecture/ui-design-system.md`, "Tokens"; ADR 0018 | diff |
| react-aria-controls | Adds an interactive control | Built on React Aria Components (or its hooks) | ADR 0018, "Decision"; `docs/architecture/ui-design-system.md`, "Stack" | diff |
| base-component | Adds a base component in `src/shared/ui/` | Ships with its first caller; every state shown on the design page | `docs/architecture/ui-design-system.md`, "Base components" | diff |
| ui-language | Adds a UI language | Entries in `languages()` and `sources()`; own catalog also in `locales/` and `loaders()` | `docs/architecture/ui-design-system.md`, "Stack" | diff |
| permissions-policy | A feature needs a browser permission | Added to `Permissions-Policy` in the same change | `docs/architecture/ui-serving.md`, "Security headers" | judgement |
| sw-fallback-rule | Changes the server's fallback rule or `src/app/app-shell.ts` routing | Both changed together | `docs/architecture/ui-serving.md`, "Service worker" | diff |
| home-screen-icons | Changes the app icon | All four PNGs exported again and committed through LFS | `docs/architecture/ui-serving.md`, "The Home Screen files" | diff |

### Docs

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| area-doc-corrected | Changes code in an area with a `docs/architecture/*.md` | That doc's now-wrong lines corrected | CLAUDE.md, "Feature references" | judgement |
| docs-corrected | Makes a line in CLAUDE.md, `docs/` or `.claude/docs/` wrong (config, env vars, commands, paths) | The line corrected, not a paragraph added | CLAUDE.md, "Docs" | judgement |
| docs-outline | Edits CLAUDE.md, `docs/` or `.claude/docs/` | No history, issue narrative, dates, measurements or copied values; points to the home | CLAUDE.md, "Docs" | diff |
| adr-shape | Adds or edits an ADR | Decision / Why / Rejected / Consequences, stating only what still holds | CLAUDE.md, "Docs" | diff |
| testbed-case | Adds or changes a media feature that depends on the files | Its case in the testbed table (`cases()` in `tools/media/testbed.py`) | `.claude/docs/design-process.md`, "What every issue carries"; `tools/media/README.md`, "The testbed" | judgement |
| xml-doc-comments | Adds an XML doc comment | Only when it adds beyond the name | CLAUDE.md, "Conventions" | judgement |

### Dependencies

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| lock-files | Bumps or adds a NuGet package | Every changed `packages.lock.json` committed, as the rule says | CLAUDE.md, "Conventions", "Lock files" | diff |
| dotnet-ef-with-ef-core | Bumps `Microsoft.EntityFrameworkCore` | `dotnet-ef` in `.config/dotnet-tools.json` bumped with it | CLAUDE.md, "Testing" (pre-commit); `scripts/tool-versions.sh` header | diff |
| node-pins-together | Changes the Node version | Every Node pin moved in one commit, the lock file refreshed | ADR 0024, "Decision" | diff |
| no-rule-suppression | Adds a suppression of a compiler, analyzer or lint rule | Removed; the code fixed instead | CLAUDE.md, "Conventions" | diff |

### CI and scripts

| Id | Trigger | Obligation | Rule | Kind |
|---|---|---|---|---|
| lfs-binary-type | Adds a binary of a new file type | Its pattern in `.gitattributes` as LFS | CLAUDE.md, "Testing" (pre-commit); `scripts/lfs-pointers.sh` header | diff |
| gate-needs | Adds a CI job that must pass | Listed in the `gate` job's `needs`, never in branch protection | CLAUDE.md, "Infrastructure", "Branch protection" | diff |
| hands-on-checks-valid | Edits `tools/hands-on/checks.json` | Each check written as the check-field list says | `tools/hands-on/README.md`, the check-field list | diff |
