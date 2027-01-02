# CLAUDE.md

Guidance for Claude Code (claude.ai/code) in this repository.

## First-time setup

```bash
# Git LFS stores every binary file (.gitattributes). --skip-repo: Husky's hooks call git lfs.
brew install bash git-lfs yq shellcheck actionlint   # bash: macOS's own is too old for the scripts and hooks; yq: the scripts and the Tools tests read workflow YAML with it
git lfs install --skip-repo
git lfs pull                    # only if you cloned before the line above

dotnet tool restore             # local tools (Husky)
dotnet husky install            # git hooks

# The UI needs only pnpm; it downloads the pinned Node itself (devEngines.runtime)
pnpm --dir src/Anichron.UI install
```

## Build & Run

```bash
scripts/verify.sh build
docker-compose -f src/docker-compose.yml up      # PostgreSQL, the one-shot migrate, API + Worker
dotnet run --project src/Anichron.API -- migrate # migrate and seed, before the hosts
dotnet run --project src/Anichron.API            # http://localhost:5207
dotnet run --project src/Anichron.Worker         # Linux only; elsewhere, its image
```

Building the images: `docs/development.md`, "Build the images".

## Testing

```bash
scripts/verify.sh                                        # every check the change needs, before a PR
scripts/verify.sh build
scripts/verify.sh test SomeProject.Tests.Unit -- --filter-method "Namespace.ClassName.MethodName"
scripts/verify.sh format --fix src/SomeProject/File.cs   # --fix repairs; no file: everything
scripts/verify.sh script-tests scripts/some.test.sh      # the helper-script tests
scripts/verify.sh integration                            # needs Docker
scripts/slots.sh --watch                                 # who holds and waits for the slots and the landing queue
```

**Start every verification through `scripts/verify.sh`**, never the tool behind it: builds, tests, formatters, linters, guards, mutation and E2E runs. Each check gets its slot, so agents don't overload the machine. A hook (`scripts/verify-guard.sh`) blocks a direct call and names the replacement; a script you write calls `verify.sh` too.

- `scripts/verification.json` holds the checks, their slots, the ones they wait for, and the files that select them. A new kind of file needs an area there.
- Without a check it judges the change since `origin/master`, uncommitted files included, and runs independent checks side by side as far as slots are free. It names integration and E2E tests a change may need, and never runs them.
- A light check waits for one of `anichron.lightSlots`, a heavy one for one of `anichron.heavySlots` (git config). A light check on named files or filtered tests waits for nothing; one on a folder waits.
- `global.json` runs `dotnet test` on Microsoft.Testing.Platform (ADR 0001) and sets the lowest SDK, rolling forward to the newest feature band (`rollForward`). CI's `setup-dotnet` steps read it.
- The integration tests run only with `-p:TestSuite=Integration`, which `verify.sh integration` sets.
- A project that runs zero tests fails the run (exit 8), so a filter (`--filter-method`, `--filter-class`) goes with a named project.

**The git hooks and CI are the gates; don't run the hooks by hand.**

- `pre-commit`: `scripts/tool-versions.sh` (`dotnet-ef` in `.config/dotnet-tools.json` must match `Microsoft.EntityFrameworkCore`; bump them together), `scripts/node-pins.sh` (the Node pins, ADR 0024), `scripts/lfs-pointers.sh` (a new binary type goes in `.gitattributes`), `scripts/docs-guard.sh`, `scripts/merge-review.sh --staged` (a merge commit changes nothing its sides didn't), and `dotnet format whitespace` on the staged C# files.
- `post-checkout`: `git lfs post-checkout`, then `scripts/branch-name-guard.sh`. Name a branch `<type>/<issue>-<slug>`, or `<type>/no-issue-<slug>` for work without an issue; `/next-work` reads the number.
- `pre-push`: only `git lfs pre-push`. CI builds and tests.
- The build enforces style and analyzer rules (`EnforceCodeStyleInBuild`), except in the image builds, CI's mutation runs and `scripts/tools-build.sh`; the full format check runs in `scripts/verify.sh` and CI.
- A commit in a worktree runs the main checkout's `task-runner.json` (`core.hooksPath` is absolute), so a hook change takes effect once it is on `master`.
- While working, run the tests you touch by name; before the PR, the whole `scripts/verify.sh`. No hook runs integration or mutation tests; run those yourself when your change needs them.

**Test projects** are named `*.Tests.Unit` and `*.Tests.Integration`. `Directory.Build.props` gives them xUnit v3, **NSubstitute** (not Moq), FluentAssertions, `System.IO.Abstractions.TestingHelpers` and coverlet. Internals are visible to test projects.

**Unit or integration?**

- Integration (`Anichron.Tests.Integration`) only for behaviour that needs real PostgreSQL: `ExecuteUpdate`/`ExecuteDelete`, transactions, advisory locks, row locking, constraint and partial-index enforcement.
- Three other integration checks: the privacy of every route (`Privacy/`); real ffmpeg in the Worker Dockerfile's `base` stage (`Video/`), the colour of a video proxy and poster, and what a proxy keeps of its source; and Linux real-filesystem behaviour (`Originals/`, `ProxyDisks/`, `LinuxFact`), how the Worker opens originals and measures the proxy disk.
- Everything else is unit, a query's SQL shape included (`ToQueryString()` on `AnichronDbContexts.NpgsqlModel()`).
- Each integration test gets its own database: `CreateMigratedDatabaseAsync` (migrated, connected as the hosts' runtime role) or `CreateDatabaseAsync` (empty, as the owner). Only a test of the migration or the role takes `CreateMigratedDatabaseAsOwnerAsync`.
- Members covered only there keep their `// Stryker disable all` and ADR 0005 row.

**Shared test infrastructure** is `Anichron.Testing` (tested by its own project, excluded from mutation). Use it instead of a private copy:

- **Time:** a `Timeline` (`Clock` is the fake `TimeProvider`, `Record`, `Watch`, `ExpectAsync`).
  - **No real-time waits in tests** (`Task.Delay`, timeouts, an `await` that can hang): a broken implementation must fail at once.
  - The exception is an `await` on a real process (git, a script, the process runner) or a real `IHost`'s lifecycle: it is bounded by `Timeline.DefaultSilenceLimit`, never left unbounded.
  - Delegates and substitutes used in loops yield and honour cancellation.
  - Recurring background work goes through `RecurringWork`.
- **Logging:** `FakeLogger<T>`.
- **EF:** `AnichronDbContexts.InMemory(...)` for data, `NpgsqlModel()` for model and SQL assertions; `freshModel: true` wherever a test asserts on the model.
- **DI scopes:** `ScopeFactories.Providing(...)`, a real container.
- **Users:** `TestUsers.New(...)`; name only the fields the test is about.

**Architecture rules** live in `Anichron.Architecture.Tests.Unit` (ArchUnitNET). Adding one: `.claude/docs/design-process.md`, "Adding an architecture rule".

### Mutation testing

```bash
scripts/verify.sh mutation                         # changed files only, one Stryker run per project
scripts/verify.sh mutation -- --retest             # after fixing survivors: their files and what changed since
scripts/verify.sh mutation -- --all                # full sweep, every target project
scripts/verify.sh mutation -- --weekly             # the weekly-only projects (the tooling), whole
scripts/mutation-runs.sh                           # where the time of the recorded local runs went
```

- ⚠️ **Never run `dotnet stryker` directly**: `scripts/mutation-changed.sh`, behind the check, runs each project against its own tests (ADR 0010) and isolates its `TMPDIR`; concurrent runs sharing one corrupt each other (`docs/mutation-testing.md`).
- **`Anichron.Tools` is mutated only weekly** (ADR 0028): a change to it starts no mutation run. Running it on demand: `docs/mutation-testing.md`, "Weekly-only projects".
- `scripts/mutation-guard.sh` (CI) enforces the setup: its rules are in its header. When it fails, fix the setup, not the guard.

#### Surviving mutants: test first, exclude only when equivalent

The gate is **100%**: one surviving or uncovered mutant fails CI. Before finishing a production change, run `scripts/verify.sh mutation` and resolve every undetected mutant in the files you touched. How it maps tests to sources: `docs/mutation-testing.md`, "The scoped local run". Run the full sweep locally only for a change beyond its files, such as a shared base class.

1. **Write a test.** A survivor is a missing test until proven otherwise. Take the expected value from an independent source, never recomputed as the code does.
2. **Exclude only an equivalent mutant**: one where no input can tell the original from the mutant. Prove it. "Hard to test" is not equivalence.
3. **Prefer a rewrite** that removes the equivalent branch (a clamp instead of a guard, an early return instead of a logging-only `if`).
4. **Suppress narrowly:** a bare `// Stryker disable once <Mutator>`. The directive covers every mutation of that mutator on the next syntax node, so check it hides no killable sibling. A whole-file exclusion is only for pure wiring, listed in `stryker-config.json` and ADR 0005.
   - Its reason goes in ADR 0005, "Individual sites", which says how the rows are kept.
5. **PostgreSQL-only code** gets a per-member `// Stryker disable all` and an ADR 0005 row. Never test it on SQLite or another stand-in.

Done when the scoped run reports `100.00%` (or nothing to mutate), or a retest after it is enough (`docs/mutation-testing.md`, "The retest"). Never lower the thresholds (`docs/mutation-testing.md`, "Why there is no slack").

Mutants that flip between runs:

- **`static readonly` initialisers** and **EF's cached model:** build such data in a property or method; model tests use `EnableServiceProviderCaching(false)` (`NpgsqlModel()`, `InMemory(freshModel: true)`).
- **EF's compiled-query cache:** an assertion that doesn't depend on the soft-delete filter reads through `IgnoreQueryFilters()`.
- **An assertion behind `?.`** never runs on null: assert presence first (`ContainSingle(...).Which`).

## The UI (`src/Anichron.UI`)

- **Commands:** the checks are the `ui-` ones of `scripts/verify.sh`; the rest are the `package.json` scripts, run from `src/Anichron.UI`. `pnpm dev` proxies `/api` to `http://localhost:5207`.
- **API contract change** (an `ErrorCodes` constant included): run `scripts/derive.sh openapi`, then `pnpm openapi`; CI fails on a stale `src/api/generated/`. A server limit the UI obeys comes from the document through `generated/limits.ts` (`openapi/limits.ts`). A screen's error messages are keyed by the server's `ErrorCode` and the client's `ValidationCode` (`src/api/problem.ts`).
- **Hooks:** a commit with a UI file runs prettier and ESLint on the staged files, and `typecheck` (incremental) and `depcruise` on the whole project.
- **CI:** `UI` runs all of them, plus the bundle budget (`.size-limit.js`, over what `index.html` loads; a raised limit needs a `Bundle limit raised: <why>` body line). `UI mutation` runs the scoped mutation run beside it. `E2E` runs `pnpm e2e` against the PR's images, one job per browser engine. Locally, `scripts/verify.sh e2e` does it all (`ui-serving.md`, "Tests").

**Session:** before any route renders, the app refreshes once and holds the session and user in memory. `src/api/session.ts` renews it with one single-flight refresh on a schedule and when visible again. A `401` from refresh signs out; a `401` from logout refreshes and retries once. Other failed starts show `src/app/StartFailed.tsx`. Data calls live apart, one module per area (`docs/architecture/ui-api.md`).

**Tabs:** login, refresh, logout and a password change run under one Web Lock. Signing in (a password change included) or out, and a settings change, are announced on a `BroadcastChannel`, so every other tab starts again, signs out or rereads the profile. Both go through the port in `src/api/tabs.ts`, composed in `main.tsx`; tests use `src/test/tabs.ts`.

**Layout:** `src/app/` (entry, providers, `router.tsx`), `src/api/`, `src/i18n/`, `src/shared/`, `src/features/<name>/`, `src/test/`, `src/design/` (dev-only design page).

- dependency-cruiser forbids: a feature importing another feature; `shared/` or `api/` importing `features/` or `app/`; anything but `app/` and the design page importing a feature, and the page anything but a feature's view file, and its pinned entries any feature; cycles; production code importing test code or the design page; `.ts` importing `.tsx`.
  - An admin screen imports no media data call and reaches no viewer or tile (`admin-calls-no-media`, `admin-shows-no-media`), and an admin data call imports no other area's (`admin-api-stays-admin`).
- Only `src/api/` touches the network: ESLint bans `fetch`, `EventSource`, `XMLHttpRequest` and `WebSocket` elsewhere.
- Repeated knowledge has one home, and an ESLint guard points to it (`eslint.config.js`, built per path category; `lint/guards.test.ts` pins each guard and exemption). Follow its message rather than copying.

**Logic in `.ts`, views in `.tsx`.** Branching, computed values, timers and hooks without JSX go in `.ts`. ESLint caps `.tsx` at `complexity` 4 and `max-depth` 2. Every user-facing string goes through `t(...)` from `src/i18n/locales/en.json`; lint fails on a literal in JSX text or user-visible attributes.

**Tests.**

- Seam 2 is the default: `renderApp(path)` renders the real route tree on MSW (`src/test/server.ts`), and a test fails on any request no handler answered (`src/test/unhandled.ts`, read in `src/test/setup.ts`'s `afterEach`).
- Assert what the user sees, plus `expect(await axeResults(container)).toHaveNoViolations()`.
- Timers are always fake.
- A test leaves no state behind: the suite runs shuffled in shared workers (`docs/mutation-testing.md`, "The UI"). A failure prints its seed; rerun with `--sequence.seed`.
- Test a `.ts` module directly (seam 3) only for a mutant seam 2 cannot reasonably kill.

**Mutation:** StrykerJS mutates `src/**/*.ts` and `src/app/router.tsx` at 100 (ADR 0014). Before finishing, run `scripts/verify.sh ui-mutation`, with the same survivor rules as the backend; a suppression's reason goes in ADR 0014. No private `TMPDIR` needed. `scripts/ui-mutation-guard.sh` (CI) guards the setup.

## Architecture

| Project | Role |
|---------|------|
| `Anichron.Core` | Domain models, `AnichronDbContext`, all Fluent config, shared utilities. References no other project. |
| `Anichron.Infrastructure` | Host plumbing shared by API and Worker: configuration (`POSTGRES_CONNECTION__*` or Docker secrets, INI bootstrap), migration under an advisory lock, the API's read-only stores. |
| `Anichron.API` | ASP.NET Core Minimal APIs under `/api/v1/`, the only web project (`libraries-are-not-web`). Owns identity, auth and admin writes; read-only for media. |
| `Anichron.Worker` | `BackgroundService`s: crawling, metadata, transcoding, proxies, bursts, reconciliation, and the work queue's executor and scheduler. |
| `Anichron.UI` | React + TypeScript SPA (Vite), served by the API image on the same origin (ADR 0012, `ui-serving.md`). |
| `Anichron.Tools` | Helper tooling, one namespace per tool, each reaching only the shared ones (`tools-keep-to-themselves`), mutated only weekly (ADR 0028). Its scripts run it through `scripts/tools.sh`, which reuses the build of unchanged sources, kept outside every worktree (`scripts/tools-build.sh`). Stands alone (`tools-stand-alone`). |

**API surface.**

- `AddApiSurface` + `MapApiEndpoints` define the HTTP surface; `Program.cs` adds host operations around it.
- `Anichron.OpenApiGenerator` composes only the surface and writes `docs/openapi/v1.json` (`scripts/derive.sh openapi`, checked by CI).
- Every route declares its responses (`ApiDocumentTests` pins them) and takes its requirements through `RequireUser`, `RequireAdmin` and `RequireRateLimit`. One that declares none needs a signed-in user (the fallback policy); a signed-out route says `AllowAnonymous`.
- A new route gets an attempt per caller in `RouteAttempts` (`Anichron.Tests.Integration/Privacy/`); an unlisted one fails by name.
- An endpoint takes its caller as an `AccessToken` parameter, never from the principal (`only-security-reads-the-principal`).
- Every API error is Problem Details (`UseApiProblems`), its code a constant in `ErrorCodes`. An unreachable database answers `503` with `Retry-After`.

**Write ownership is split by domain.**

- **The Worker is the only writer of media data** (`MediaAsset`, `Metadata`, `ProxyFile`, `Burst`, `BurstCheck`, reconciliation, soft-deletes). The exceptions: an admin's removal of a storage config deletes it through `IStorageConfigRemovals`, and a user's deletion deletes the user's configs; each delete cascades to their media.
  - The API never touches `AnichronDbContext` outside DI wiring (`api-reaches-data-through-repositories`, `only-worker-writes-media`).
  - The one exception: `AssetInteraction`, written by the API through `IAssetInteractionWriter` (plain records in and out): one asset, or `hidden` on a batch. It checks only `VisibleTo`, never `NotHiddenFor`, so a hidden asset can be unhidden. A first write that loses the `(UserId, AssetId)` race reloads and reapplies once.
- **The API owns identity, auth and admin writes**, through its services and `IUnitOfWork.SaveChangesAsync`. The exceptions: stopping a storage config (`IStorageConfigStopper`) or deleting a user (`IUserStopper`) runs its own, both in `EfStorageConfigStopper`, and the Worker's `TokenCleanup` handler deletes expired refresh tokens.
  - An account change runs its own transaction too, under a lock on the user's row (`EfUserRepository.ChangeAccountAsync`, ADR 0031).
  - A sign-in, a refresh and a sign-out write their session under that lock too; only registration saves a session outside it.
  - A removed storage config is deleted through `IStorageConfigRemovals`: by the API's stop when no work runs on it, otherwise by the Worker's next scheduler tick (`work-queue.md`, "Stopping a storage config").
  - A user's deletion deletes the user's configs only when none has running work (`StopUserAsync`, same section).
  - It also writes the user's seen days through `ISeenDayWriter`; a first write that loses the `(UserId, Date)` race counts as success.
  - Library visits are written only by the API, through `ILibraryVisitWriter`'s upsert (`only-api-writes-library-visits`).
  - Per-user settings, the members of `IUserSettings`, are written only through `ProfileService` (`only-profile-service-sets-settings`), one `PUT` per setting under `/users/me/`.
  - Sign-in tries are written only by the API, through `ISignInFailures` and never `SaveChangesAsync`: its upsert, its expired-row delete, and its clear on success (a right current password included) and in a password reset (`only-api-writes-sign-in-failures`, ADR 0025).
- **Work items** are inserted only through `IWorkQueue`. The API's only other writes to them are an admin's cancel and a storage config's stop (`IWorkItemCanceller`), and the cascade of a config's removal. Handlers live only in the Worker (`work-queue.md`). Raw SQL naming the table is beyond the architecture rules and is for review.
- **Proxy orphans** and **Worker presence** are written only by the Worker (`only-worker-writes-proxy-orphans`, `only-worker-writes-worker-presence`).
- **Schedule intervals** are written only by the API; Workers read them at every tick (`only-api-writes-schedule-intervals`, ADR 0023).
- The API's web host never touches the database at start-up (`WebHostStartTests`), and the Worker never migrates. The API image's `migrate` command (compose's one-shot `anichron-migrate`, which the hosts wait for) migrates under a PostgreSQL advisory lock, grants the runtime role, seeds the bootstrap admin and runs `ADMIN_RESET`, each logging a temporary password (`scripts/migrate-passphrase.sh` reads it).

### Storage Layout

```
/data/originals/<user>/   storage, mounted :ro at the SAME path in the API and that user's worker
/data/proxies/            local SSD; Worker writes, API reads (fixed StoragePath.ProxiesRoot)
```

- Proxy paths derive from content: `/data/proxies/{hash[0:2]}/{storage_config_id:N}-{hash}/{type}`. A retry overwrites its own debris; the config id keeps two users' identical files apart. `IProxyDirectoryStrategy` owns the rule.
- `ProxyFile.ProxyPath` is relative to `/data/proxies/`; `MediaAsset.FilePath` is relative to the storage config root.
- The API reads files only through `IProxyStore` and `IOriginalStore`, never `IFileSystem` (ADR 0007). A new kind of read is a new store method.

### Feature references (`docs/architecture/`)

Read the file before changing its area, and fix what your change makes wrong in it.

- `data-model.md`: entities, indexes, query filters, converters, NodaTime. `docs/schema.sql` is the authority on columns.
- `ingestion.md`: crawl, classification, reconciliation, Live Photos, proxies, bursts, duplicates, failure ownership.
- `work-queue.md`: lifecycle, adding a kind, the handler contract, proxy sweeps.
- `worker-tasks.md`: every Worker task and a crawl's steps in two diagrams, and where a new task fits.
- `ui-serving.md`: serving rules, security headers, E2E setup.
- `media-reads.md`: `IAssetViewReader`, selections, proxy URLs, interaction rules.
- `ui-design-system.md`: stack, tokens, themes, components, accessibility checks.
- `ui-api.md`: the session, where data calls live, the signed-in user, the failure shape.

### Docs

`scripts/docs-guard.sh` (pre-commit and CI's `Docs` job) fails on a paragraph, list item or table cell over its word limit in CLAUDE.md, `docs/` (except `docs/agents/`, which a skill writes) or `.claude/docs/`.

- Docs are outlines: what holds, and where it lives in the code.
- No history, issue narratives, dates or measurements. Those go in the commit and the PR.
- Never copy a value, list or rule that lives in code, config or another doc; point to it.
- A file pointer names the file that holds what the line says, not one that only uses it.
- When code changes, correct the line that became wrong. Don't add a paragraph about the change.
- An ADR is Decision / Why / Rejected / Consequences, and states only what still holds.

## Conventions

- **Enforced by the build** (`TreatWarningsAsErrors`, `src/.editorconfig`, central package management, `dotnet format`): file-scoped namespaces matching the folder, `camelCase` private fields without underscore in production code, `I`-prefixed interfaces, 4 spaces, LF, `AnalysisMode=Recommended`, package versions only in `Directory.Packages.props`. Fix the code, don't suppress the rule.
- **Lock files:** CI and the image builds restore in locked mode. After a package bump, run `dotnet restore src --force-evaluate` and commit every changed `packages.lock.json`, the test projects that reach a package through a project reference included. Renovate does this itself (`renovate.json5`).
- **XML doc comments** only when they add information beyond the name. A summary needs a `<param>` per parameter (RCS1141); short ones are fine.

## Multi-User Design

- Each user has private `UserStorageConfig`s pointing at storage roots. `RootPath` is globally unique and a **container** path, the same in every container (`/data/originals/<user>`).
- Workers: one per user (`WORKER__USER` + the required `WORKER__ROOTPATH`), or one for all users (configs added through the admin API).
- **Media is private per user.** Every media read goes through `MediaAssetVisibility.VisibleTo(userId)`: owner only, enabled config only, never soft-deleted, even under `IgnoreQueryFilters()`. Related data needs its own filter.
- "Not visible" is **`404`, never `403`**, so asset ids cannot be probed.
- **The admin role reads no media**, only operational data (ADR 0033, "Decision"); its counts of a user's and each config's photos and videos go through `CountedForAdmin`. An admin is still trusted with account recovery and storage mapping, so they can reach any library.
- `AssetInteraction` state is per user, never shared.

## Infrastructure

- **Images:** the Worker is Ubuntu, multi-arch (amd64 + arm64); its base image and native packages are in its Dockerfile (ADR 0009, 0016). The API is Alpine. Both run as the base image's `APP_UID` (each Dockerfile's final stage; the Worker's pins it), the Worker as `WORKER_RUN_AS` when set. The Worker's user owns `/data/proxies` (ADR 0032).
- **CI** (`.github/workflows/ci.yml`): images push only after `CI gate` passes, tagged `sha-<hash>`, `edge` on master. A release promotes them (`docs/releasing.md`).
  - A draft PR runs no CI or CodeQL; its gate passes as `Draft, no CI`, never as `CI gate`.
  - A master push never mutates beyond the UI baseline; one whose tree passed `CI gate` on its PR only publishes images and that baseline (`scripts/tested-on-pr.sh`). The full sweeps, reports and badges run weekly (`docs/mutation-testing.md`, "The weekly full run").
  - A failed master push or weekly run opens a "Full run failed" issue assigned to the maintainer (`scripts/full-run-report.sh`).
- **Branch protection** requires only `CI gate`, `CodeQL` and CodeQL's two `Analyze` jobs (ADR 0020); renaming one of those jobs needs branch protection changed with it. A new required job goes into the gate's `needs` (`scripts/ci-gate.sh`, which fails one left out), never into branch protection.
- **Backend jobs skip** on a PR whose every path `scripts/changed-areas.sh` counts outside the backend (its header lists them). A job that should skip with the backend gets `needs: changes` and `if: needs.changes.outputs.backend == 'true'`; the gate reads its skips from each job's `if` (`scripts/ci-gate.sh`'s header).
- **Merging a PR:** only through `scripts/land.sh` ("Landing work"), from an open PR. It merges once every required check passes and `## Done` is clean (`Anichron.Tools.Land.Lander`); no other confirmation from the maintainer is needed (a changed look's is a `## Done` row).
  - The one exception: Renovate's routine PR merges itself, and the maintainer merges its others (`renovate.json5`, ADR 0024). Never turn on auto-merge for another PR, and don't push to Renovate's branches.
  - When a Renovate PR fails on one package, bump that package with its code change in your own PR; Renovate then drops it from its PR.
- **A fork's PR** is never checked out, built or run on this machine, not even in a worktree: its hooks, scripts and build files are its author's code. Read it with `gh pr diff`, and never approve its CI run; that is the maintainer's.
- **A new action** in a workflow is pinned as ADR 0024 says.
- **Configuration** (env vars):
  - The PostgreSQL connection comes only from `POSTGRES_CONNECTION__*` or Docker secrets. The API and Worker connect as the runtime role, which `migrate` makes from `POSTGRES_RUNTIME__*` (`RuntimeRole`); only `migrate` connects as the owner.
  - `CORS__ALLOWEDORIGINS`: empty for same-origin. A listed origin must be same-site with the API (`docs/self-hosting.md`, "Cross-origin access").
  - `X-Forwarded-For` is trusted only from loopback, `FORWARDEDHEADERS__KNOWNPROXIES` or `KNOWNNETWORKS`. Rate limits partition on the resulting IP, so a reverse proxy must be listed. Never trust the Docker bridge for a published port.
  - Rate limits: `RATELIMIT__SENSITIVEPERMITLIMIT`, `RATELIMIT__REFRESHPERMITLIMIT`.
- Registration requires an admin invite, except for the first user (bootstrap admin).
- **Observability:** `GET /api/v1/healthz` (not in the OpenAPI document). Logging is the console logger with `LoggerMessage` source generation (`logging-is-source-generated`; `BeginScope` is allowed). No JSON logs or OpenTelemetry.
  - A log at `Information` names media by asset id, never by a path under a storage root: the operator need not see a user's file names. A path goes in `Debug`, or in a `Warning` or `Error` the operator must act on.
- License: AGPL-3.0.

## GitHub References

- **Issues:** https://github.com/bitbiter-dev/anichron/issues
- **Wiki** (early ADRs that older issues link to): https://github.com/bitbiter-dev/anichron/wiki. New ADRs go in `docs/adr/`.
- **What to work on next** (`/next-work` lists it):
  1. An open `high-priority` issue goes first (`docs/agents/triage-labels.md`, "Priority").
  2. Otherwise, an open `ready-for-agent` issue with no open blocker, in the order the epic milestones list.
  - A `needs-design` issue is picked only to write or approve its note (`/design-issue`); a `needs-triage` issue waits for a grilling session with the maintainer.

## Code graph (who uses a symbol)

Ask the graph before grepping for a C# symbol's callers, references or implementations:

```bash
scripts/graph.sh affected <Symbol>   # everything that depends on it, tests included
scripts/graph.sh explain <Symbol>    # direct callers and callees
```

Grep stays the tool for text, config and anything that is not a symbol.

## Landing work

Drafts run no CI, and `scripts/land.sh` gives one PR at a time on this machine the landing turn; a failed run goes on to its end beside the next PR's. After implementing, don't pause for the maintainer, except for a look check (`docs/architecture/ui-design-system.md`, "Reviewing the look", which also says when, tests and all):

1. Run `scripts/verify.sh` until it passes, walk the Definition of Done (`.claude/docs/definition-of-done.md`), and commit.
2. Start `scripts/verify.sh mutation` and `scripts/verify.sh ui-mutation` in the background; each skips when its area is unchanged. The backend one runs only the unit tests of the projects it mutates, so it is no full unit-suite run; CI's is, and needs no local one.
   - Any other check may run in the worktree meanwhile, but no second backend mutation run (`docs/mutation-testing.md`, "Running it").
3. Push and open a **draft** PR in the DoD's PR shape, so the work is visible. Then run `/mattpocock-skills:code-review` while mutation runs, as `.claude/docs/design-process.md`, "Skill by skill", adapts it.
4. Fix the findings and the surviving mutants. Then spawn the `dod-reviewer` once, last, with only the PR number, and replace `## Done` with its block.
   - After a later fix commit or a conflict resolved while merging master, spawn it again with `model: sonnet`: a delta review (`Anichron.Tools.Dod.Context`). Pass `sonnet` only when the body already has a `Reviewed at`. A clean merge needs no run.
   - Run mutation again only if the fix or the resolution changed code in the mutation scope.
   - After fixing a local backend run's survivors, run `scripts/verify.sh mutation -- --retest`. When its pass is enough before `land.sh`: `docs/mutation-testing.md`, "The retest".
   - After recording a `## Ruling` or a `## Look`, run `scripts/dod.sh apply <pr>` instead of the reviewer.
   - A merge commit holds only the merge and its conflict resolution; commit any fix after it (`pre-commit` runs `scripts/merge-review.sh --staged`).
   - After resolving a conflict with master, run `scripts/merge-review.sh` and check every hunk it prints against both sides. `land.sh` stops on a conflict and gives up its turn, so do this outside its lock.
   - A DoD verdict you dispute goes through the DoD's "Overturning a verdict"; one that still stands stops the work there.
5. Run `scripts/land.sh` in the background from the main checkout, `(cd .claude/worktrees/<name> && scripts/land.sh); echo "exit $?"`: it removes its worktree, and a shell left there hides the exit code. Its header gives each exit code. Don't watch it with Monitor: on its exit notification, report the outcome and the reason. On a failure, fix the cause and run it again.
   - **Exit 4:** start each `gh run watch` it printed in the background. Once every one has exited, fix everything that failed in one round and land again, not earlier.
6. Once merged, delete the issue's entry from its milestone's order; never mark it done or closed (`.claude/docs/design-process.md`, "Milestone orders").

- Work that must not wait for the locks: ask the maintainer for `skips-queue` (`docs/agents/triage-labels.md`, "Skipping the queue").
- Don't poll CI (exit 4's `gh run watch` is the exception), cancel another PR's run, or delete the remote branch (GitHub does on merge).
- On a CI failure, read the failed job's summary and `gh run view <id> --log-failed`, not the whole log.

## Engineering process (objection, first caller, design note)

Agents write issues, designs and code; the maintainer sets requirements and decides. Before writing an issue, designing, implementing or reviewing, read `.claude/docs/design-process.md`.

- **Objection:** when the requirement, design or spec is wrong for the system, object on the issue, relabel it and stop.
- **First caller:** every building block ships with the code that first uses it.
- **Design note:** an issue that changes the system's shape gets one, approved before `ready-for-agent`.

## Agent skills

### Issue tracker

GitHub issues in `bitbiter-dev/anichron`, through the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

The five canonical roles plus `needs-design`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `GLOSSARY.md` (written lazily by `/domain-modeling`) plus `docs/adr/`. See `docs/agents/domain.md`.
