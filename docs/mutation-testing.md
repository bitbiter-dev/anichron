# Mutation testing

Stryker.NET (backend) and StrykerJS (UI), both gated at 100%, the tooling only weekly ("Weekly-only projects"). How to work with survivors is in CLAUDE.md, "Mutation testing". This file covers how the setup works and why.

## Running it

- **An agent starts a run with `scripts/verify.sh mutation` or `ui-mutation`,** the script's flags after `--` (CLAUDE.md, "Testing"). Those hold no slot themselves: the scripts below take a heavy one per step, and holding one around them would block a machine that has a single slot.
- **Full sweep:** `scripts/mutation-changed.sh --all`, every target project whole, the weekly-only ones included. Every setting that affects the measurement lives in `src/stryker-config.json` or `scripts/stryker-sweep.sh`, so a local run judges exactly as CI does.
- **Every run goes through `scripts/stryker-sweep.sh`.** It runs a project against only its own unit test project (ADR 0010), restores first and fails on `Analysis of project … failed`. Without that, Stryker silently leaves the project unmutated and still reports a score for the rest. What it builds: its header.
- **A local run builds into an output of its own** (`MutationScripts`), so every build, test and format check, an IDE's included, may run beside it in the same worktree.
  - Not a second backend mutation run in that worktree: the two would share the output.
  - A source edited before Stryker has compiled it is part of the run.
- **An errored mutant is retested once** (`GLOSSARY.md`) in the same run: the sweep runs Stryker again over the errored spans alone, with the run's own arguments but its narrowing (`ReportRetest.Arguments`), and splices the results in (`ReportRetest.Splice`).
  - One that is not detected then fails its project's run by name. A retest without a result for an errored mutant is refused.
  - A span also covers the mutants nested in it; their retest results are discarded.
  - The JSON report and the step summary, which names each retested mutant, are authoritative; the HTML report stays the first pass's.
- Stryker exits `2` below `break`, so CI treats any non-zero exit as failure.
- The HTML report shows each survivor in its source context.
- **A test that starts the built tool** as a process of its own clears Stryker's variables for it (`BuiltTool`). Otherwise Stryker loses the test's coverage and runs it for every mutant.

### The scoped local run

`scripts/mutation-changed.sh [--base <ref>] [--print] [source files…]`

- It collects every changed `.cs` file (committed, staged, unstaged, untracked) and runs Stryker once per project (ADR 0010). It runs those projects' unit tests first, because a failing test fails its project's run. Only `--all` runs the whole unit suite; otherwise CI does.
- **Test → source mapping** for a changed `<Name>Tests.cs`: `<Name>.cs`, else the file declaring type `<Name>`, else the file named after the longest leading CamelCase part. A test it cannot map exits `1`; pass the sources it covers.
- **A changed test support file** (a C# file in `<X>.Tests.Unit` that is no `*Tests.cs`) reaches only `<X>`: no other project runs against those tests (ADR 0010). CI runs `<X>` whole.
  - A local run narrows it to the sources with a mutant that only the affected tests kill, by the killer sets (`GLOSSARY.md`) earlier runs recorded, and those without a usable result: `SupportNarrowing`.
  - It prints each narrowing. When it cannot tell what uses the file, or no usable result is recorded, it runs `<X>` whole and says why.
- **A deleted C# file** plans nothing by itself: what used it is changed too. A deleted `*Tests.cs` maps as a changed one does; one named after a file deleted with it plans nothing, and one that names no source file runs its project whole. A rename is a deletion and a new file.
- **Mutation targets** are the projects where `IsMutationTarget` is `true` (`scripts/mutation-targets.sh`). An opted-out project also needs `!**/<Name>/**` in `stryker-config.json`; `mutation-guard.sh` keeps the two in agreement.
- **What it cannot see:** a change that weakens the tests of an untouched file, a deleted test's kills in files it did not name included, or a change to a shared base class. The weekly full run catches those; run the full sweep for a shared base class.
- **What a narrowed run cannot see** besides, until CI's whole run:
  - use of a support file without its name: reflection, a collection fixture named by a string, or static state it leaves for another file's tests;
  - a kill that moved since the recorded run though the mutated source did not change: another source file, a package or a test changed, or a test on another branch made it.
- **On a pull request** CI runs the same scope (`--matrix`), without the narrowing of a changed test support file. A changed `*Tests.cs` it cannot map adds a run with `--since` instead ("Changed tests in CI").
- **A change a scoped run cannot see** runs whole only the projects it reaches, locally as in CI, each named with its `reason`; the others keep their scoped runs. `MutationChanged` (`src/Anichron.Tools/Mutation`) lists which change reaches which projects.
- **Paths a plan leaves out:** `since.ignore-changes-in` in `stryker-config.json`, the one list the scoped plan and `--since` both read. Most cannot alter a mutation result. A file a unit-test project includes can, so a change to one still runs the project those tests cover whole (`MutationSetup.TestInputs`).
- **A clone can hand its runs to a runner of its own,** such as one that uses another machine: `git config anichron.mutationRunner <absolute path>` for the backend's, `anichron.uiMutationRunner` for the UI's. The contract is in the header of `scripts/mutation-hand-over.sh`; its queue and status, in that of `scripts/slots.sh`. CI and a clone without the setting run in place.
- **Why a private `TMPDIR`:** the MTP runner passes the active mutant through `$TMPDIR/stryker-mutant-<n>.txt`. Two runs on one machine overwrite each other's mutant and report false survivors.
- **Why not `--since` locally:** inside a worktree Stryker joins each changed path to `.git/worktrees/<name>/`, matches no file, tests 0 mutants and exits `0`. `--with-baseline` has the same flaw.

### Weekly-only projects

- **Which:** the targets that set `IsMutatedWeeklyOnly` in their csproj (ADR 0028). `scripts/mutation-targets.sh` lists each target's kind for the plan, CI's included, and for `mutation-guard.sh`, which fails when one that ships is among them.
- **A change to one,** its tests or a file only they include plans nothing, in CI, locally and in a retest. The output names the paths and says why. A change that runs every target whole leaves them out too.
- **The weekly full run** mutates them whole, at the same thresholds.
- **On demand:** `scripts/verify.sh mutation -- --weekly` sweeps them alone, after their unit tests. A source file passed by hand is mutated too, which is the short way to check a survivor's new test.
- **A retest never covers them,** not even after such a run. It names their changed files and those with a survivor.

### The retest

`scripts/mutation-changed.sh --retest [--base <ref>]`, after a local run with survivors is fixed. It is a run of its own beside the scoped one (`GLOSSARY.md`, "Mutation retest").

- **What it retests,** and which recorded run it starts from ("The record of local runs"): `MutationRetest`. A merge of master, a rebase onto another commit or another `--base` leaves none.
- **It refuses** without a usable run (one that swept only weekly-only projects is none), and after a change that can alter any earlier result, such as a project file or a package. `RetestScope` lists what each changed file means.
- **A changed test support file** is narrowed as in the scoped run, and its result says to what. One it cannot narrow, a deleted one or one that is not C# is left out. A changed test counts together with one the branch changed before.
- **What it cannot see:** what a narrowed run cannot, and a kill lost in a file it does not retest. Its result names the left-out support files, and the changed tests whose own subject it does not retest, an earlier retest's included.
  - What else can lose such a kill is not named: a changed test whose subject it retests, a changed source file, and a changed file that a test opens by its path.
- **Before landing** a passing retest with the default `--base` is enough when its result leaves out no test support file. One that leaves out any is followed by a full scoped run. CI runs the whole scope either way.

### Changed tests in CI

- A changed `*Tests.cs` that names no source file plans `<Project> (changed tests)`: `--since:<merge-base>` on the test's own project. Stryker runs every mutant a test in a changed file covers.
- The run excludes the project's changed sources with `-m`; the project's scoped run tests them.
- `since.ignore-changes-in` must hold the LFS fixtures: libgit2 does not run the LFS filter, so they always differ. `since.enabled` stays `false` (the guard).
- **What it cannot see:** mutants covered by a changed base test class whose tests run in its derived classes.

## The UI

- StrykerJS with the Vitest runner, configured in `src/Anichron.UI/stryker.config.json`. Scope: ADR 0014. Guard: `scripts/ui-mutation-guard.sh`.
- `scripts/ui-mutation-changed.sh` runs the whole scope in incremental mode (ADR 0014): a mutant whose code and covering tests are unchanged keeps its result from the baseline, `reports/stryker-incremental.json`.
- **The tool** `src/Anichron.Tools/UiMutation` plans, seeds, runs StrykerJS, records, merges and promotes. Every caller goes through `scripts/tools.sh ui-mutation <command>`; `ui-mutation-changed.sh` is its `changed` command.
- **Artifact names** come from `scripts/tools.sh ui-mutation artifacts` (the guard's header says where else one may appear).
- **The baseline** is the `incremental` artifact, published by every green master push and weekly full run. Its commit is its run's head commit. A run without a local baseline seeds from the master one whose commit is the newest ancestor of `HEAD` (`Seeder.cs` in `src/Anichron.Tools/UiMutation`). A seed drops its errored mutants (`BaselineFiles.Place`), so the run re-tests them.
- **Only a run on this repository's own branches** seeds or is promoted, never a fork's (`ActionsPort.cs`).
- **What a run measured** travels with a PR's artifacts: the commit and the setup fingerprint (`ui-mutation fingerprint`). A run seeded under another setup records the seed's.
- **A pull request's run** seeds first from that PR's newest run, passed or failed (its `run` artifact, `--pr`), unless it started before the newest weekly baseline or its fingerprint is not `HEAD`'s. Every run that writes a file keeps it there; a passing one also keeps it under its tree for promotion.
- **A split run** is `.github/workflows/ui-mutation-split.yml`: a pull request's (`UI mutation`) or a full sweep. Its plan (`scripts/tools.sh ui-mutation plan`, by the caller's `pr`) seeds once and takes a shard per `Planner.ShardCap` estimated re-tests, or source lines without a baseline (`ShardSplit.cs`).
  - Shards take whole files, balanced by the test runs the baseline recorded plus a fixed cost per mutant run (`Estimates.MutantRunCost`); files that do not fit are split anew over one shard more.
  - Each shard after the first takes its files, shard 1 the `mutate` list without every other shard's (`PlanFile.MutateOf`, checked by `ShardPlan.cs`), so a file the plan missed still lands in shard 1.
  - The estimate (`Estimates`) applies StrykerJS's reuse rules to the baseline, running no test. Each shard records what StrykerJS logged re-testing (`StrykerLog.cs`, its line pinned by `stryker/reused-count.test.ts`), and the merge warns when the estimate lands beyond `Estimates.Tolerance` of their sum, or a shard logged none.
- **The gate is the merged report.** A seeded shard's report carries the baseline's results for other shards' files untested, so its own score never decides. The merge job (`ShardMerge.cs`, whose tests pin its refusals) keeps a PR's merged file as its run and requires 100% of its tally (`Tally.cs`, refusing errored mutants by name), wall-clock timeouts not detected.
- **A full sweep** plans with `--pr 0`: every mutant of master's baseline under any setup, or each file's lines without one, and no seed for the shards, which run with `--force`.
- **Narrowing is whole files,** except the re-run below: only a shard narrows (`StrykerArguments.cs`), its files checked against the scope at run time (`ShardPlan.cs`) (the guard's header says what it allows).
- **A wall-clock timeout is re-run once** (`GLOSSARY.md`), at the end of each StrykerJS run the tool starts, a reused one included: its span alone, forced, one at a time on a larger budget (`StrykerArguments.Rerun`).
  - A shard re-runs only its own files' (`PlanFile.Owns`). The re-run's report replaces the first under the first's config; one holding other mutants than the first's is refused, and the run fails.
  - One that remains fails a `changed` run, a master push's included, and counts as not detected at the gate.
- **A master push** publishes, through `Promoter.cs`, the first that applies. The weekly full sweep resets what chained incremental runs carried forward.
  1. A full sweep (`UI baseline sweep`), when `HEAD^` has another measurement setup.
  2. A run from the red baseline; a full sweep when it cannot be listed or fetched.
  3. Its PR's file (kept under its tree), when its fingerprint is `HEAD`'s.
  4. A full sweep, when master has no baseline or one under another setup.
  5. Master's baseline, when no UI file changed since; else an incremental run from it.
- **The red baseline** (`GLOSSARY.md`) is the `red` artifact: a complete failing result of `UI baseline sweep`, or of a run that started from one (`Undetected.IsRedBaseline`). The weekly full run keeps none (the split's `keep-red`).
  - It applies under `HEAD`'s measurement setup, from the newest ancestor, unless a green baseline is at its commit or a newer one (`Seeder.NewestRedAsync`). No PR's file is promoted over it.
  - The run drops its undetected mutants (`Undetected.cs`), so it always re-tests them and what changed since, even with no UI file changed (`changed --red`).
  - Nothing left undetected publishes the baseline. Otherwise the run fails naming each, and its result is the next red baseline.
  - A run without a result keeps nothing, so the red baseline before it still applies. After a sweep without a complete result, the next push sweeps again, unless an older red baseline applies.
- **What incremental cannot see:** a change to a view, a catalog or test support that turns a recorded kill into a survivor. The weekly full run catches it. A local baseline whose commit is unknown is discarded.
- **The measurement setup** is what can change a mutant's result beyond the code and its tests: the StrykerJS and Vitest configuration, the patches and plugins, and the resolved versions of the test toolchain in the lockfile (`MeasurementSetup.cs`, listed by `ui-mutation setup`). Any other dependency bump is a code change: incremental, re-measured by the weekly full sweep.
  - A lockfile that resolves no version for a toolchain package stops the run.
- **A change to the measurement setup** (`ui-mutation setup`) stays incremental in a PR and locally, but its results never seed a later PR run nor get promoted. Its master push runs every mutant.
- No `TMPDIR` hazard: each worktree has its own sandbox, and the mutant is passed in process.
- **`vitest.related` is off.** Per-test coverage already picks a mutant's tests; the related filter also drops a test file whose import of the mutated file Vitest cannot trace, such as a fresh-copy import with a query, and its mutants survive.
- **Test files share a worker** (`isolate: false`), so a leak between tests would count as a kill. The suite runs in shuffled order everywhere and must pass in any order.
- **Mutant runs share a kept worker** (`GLOSSARY.md`): `vitest.configFile` (`stryker/vitest.config.ts`) runs them on the pool in `stryker/kept-threads.ts`, and the patched runner calls its policy.
  - A fresh worker serves a static mutant's run and the run after it, the run after the dry run, and the run after one whose reported heap passed `heapLimit`. A filtered run that completes no test, or whose tests failed only by an unhandled error (`stryker/unhandled-errors.ts`), runs again on a fresh worker.
  - Bail runs inside the worker (`stryker/bail-runner.ts`); Vitest's own bail stops a run by stopping its worker.
  - A kept worker never ends, so nothing a test file opens may outlive it: `renderApp` removes the router's `window` and `document` listeners (`src/test/listeners.ts`), and `stryker/setup.ts` closes the TCP handle MSW leaves behind each socket it closes (`stryker/socket-handles.ts`).
  - The pool builds on Vitest's experimental pool API; its tests in `stryker/` run against the real Vitest, so a bump that breaks it fails them.
- **Each test file reports only its own coverage.** In a shared worker the runner's coverage object outlives the file, so each file would resend all earlier coverage and the dry run aborts. `src/Anichron.UI/patches/` hands each file its maps and empties the object in place (instrumented modules keep it); a runner upgrade drops this hunk once upstream does the same.
- **The runner's patch** also puts the test filter on each test specification (a kept worker never rereads the config), calls the pool's policy, and closes the pool on dispose. Every decision about workers is the pool's.
- Both scoped scripts run their heavy commands under the machine-wide `heavy` lock (`HeavyLock.LockAsync`), so parallel worktrees take turns instead of competing for CPU.
  - **A clone can set how many hold it at once,** for its machine: `git config anichron.heavySlots <number>`.
  - The work that started earlier goes first: a branch's work starts when it first asks for a lock (`WorkPlace`). Labelled work goes ahead of it (`docs/agents/triage-labels.md`, "Skipping the queue").
  - Within one work, short runs go ahead of whole sweeps until a sweep has waited its limit (`TurnOrder`). A waiting run says why it waits.
  - A scoped run keeps one slot from later work between two of its steps (`LockQueue.ExpectAsync`).
- **`concurrency` follows the backend's rule** (the settings table below), so the runs that share the `heavy` lock fit the machine: an overloaded run times out, and each timeout costs a re-run.
- **Keep code out of import time.** Code run outside a test (module scope, a test file's top level, a request still in flight when a test ends) makes its mutants static: each one runs the whole suite. Build values in a function; ESLint rejects module-scope functions and literals in the scope.
- **A static mutant that tests also cover aborts the run** after the dry run, listing its lines and those tests. The reporter is `src/Anichron.UI/stryker/static-leaks.ts`. Known causes:
  - Something outlived its test. `src/test/setup.ts` settles `renderApp`'s queries and mutations before a test ends.
  - An `afterEach` threw in an expected failure (`it.fails`), which skips the hooks after it, Stryker's included. The setup's own never throws: its `aroundEach` throws what the `afterEach` found.
- **`timeoutMS` is generous on purpose.** A timeout restarts the runner, and its kept worker, a thread, dies with it; the next mutant then runs on a cold Vitest and can time out too: that one is a wall-clock timeout as well. Loops are caught by Stryker's hit limit, not by the timeout.
- **The time limits allow for a busy machine,** so that load alone fails no run. They count real time, which other worktrees' runs take from this one:
  - per test: `testTimeout` in `vite.config.ts`, for a plain run and a mutation run alike. `timeoutMS` stays above it, so a slow test fails by name before its mutant times out;
  - the initial test run: `dryRunTimeoutMinutes` in `stryker.config.json`.
- **A local `vitest` run caps its workers** (`maxWorkers` in `vite.config.ts`), because it takes no `heavy` lock. CI has its runner to itself and keeps Vitest's default; under StrykerJS the runner's patch sets one worker each.
- **The tool picks each StrykerJS run's shuffle seed** (`UiScripts.SeedVariable`) and says it when the initial test run fails, with the kind of failure and the failed tests (`StrykerLog.FailureOfInitialRun`, its lines pinned by `stryker/initial-run.test.ts`).
  - Replay the order with `scripts/verify.sh ui-test -- --maxWorkers=1 --sequence.seed=<seed>`.
  - The initial run bails, so it names the first failed test, not every one that would fail.
- **A mutant runs its hinted killer first** (`GLOSSARY.md`): `stryker/killer-first.ts` wraps the Vitest runner and runs that test alone, then the whole covering set unless it killed. A survivor, timeout or error is decided as without it.
  - The tool writes the hints (`KillerHints.cs`) to the file `killerFirst.hints` names: `changed` from the baseline it starts from, `plan` from its seed for the shards. `plan` copies them and the seed beside the plan, and `shard` puts them back (`PlanFile.Carries`). No baseline, no hints.
  - A hint whose test no longer covers the mutant is no hint. After a run the tool says how many of the hinted mutants it re-tested their hint alone killed.
- **CI drives the patched runner both ways** (`stryker/vitest-runner.test.ts`): a mutant no test fails survives, and a filtered test inside a `describe` kills (stryker-js#6265). After a runner upgrade, recapture `stryker/killer-first.fixture.json` (a baseline mutant and what StrykerJS handed the runner for it, read by both test projects); a full sweep whose hints almost never kill means the key drifted.
- Don't use `--logLevel debug`: it crashes the Vitest runner (stryker-js#6272).

## The record of local runs

Every run of either script on this machine records what it did, so a change to the scope or the setup starts from data.

- `scripts/mutation-runs.sh` reports on every recorded run (its header); a run prints its own times at the end.
- A record is one JSON file under the common git directory (`RunStore`), so all worktrees share it and no commit can hold it. It names the branch, files and machine state of its run: quote nothing from it in an issue, a PR or a commit.
- **Its fields** are `MutationRun` and what it holds (`src/Anichron.Tools/Stryker/Runs`). Raw reports are not kept; a backend result keeps its file's killer sets (`KillerSets`).
- **Phases** come from the lines the step prints: `SweepPhases` for the backend, `StrykerLog.Phases` for the UI. After a Stryker upgrade that rewords one, its time counts to the phase before it.
- **A failed initial test run** of the UI is kept as `InitialRunFailure`; the report lists each with the machine's load.
- **The machine's state** (`Machine`) is read without root. What a platform does not offer stays empty.
- **`Inputs`** is a fingerprint of a step's scope and the files it is built from (`MutationSetup.InputsOf`), so a repeat after a pass shows. A file a test opens by its path (`RepositoryFile`) is not in it. `Uncommitted` names the files of every target project but the weekly-only ones that differed from the run's commit.
- **A retest and a narrowed run read the record** ("The retest", "The scoped local run"); nothing else depends on it.
- Recording never changes a run's result: what fails is said and left out. CI's runs, `--print` and `--matrix` record nothing.

## CI

- `Mutation targets` plans the runs (`scripts/mutation-changed.sh --matrix`): the changed files, plus the projects run whole (an empty full list fails). Nothing to mutate passes. `Mutation — <project>` runs one matrix job per planned run. `Mutation` merges the reports (`ReportMerge.cs`), names each undetected mutant in its summary and fails in its **last** step, so the summary and report still upload.
- **A large run is split** into shards of whole files, a planned run each (ADR 0010). `RunShards.cs` says when, and which shard takes a file the plan missed. A `(changed tests)` run is never split: only Stryker knows its mutants.
- **How even the shards are:** `Mutation` lists each split run's shards in its summary and warns when one has far more covering tests than the average (`ShardEvenness.cs` has the limit). It never fails the job.
- The merge refuses inputs it cannot trust: a missing report, a file a run had to mutate that its report marks as left out or does not list (`PlannedRuns.cs`), a file tested in two reports, a test id with two names, or differing schemas or thresholds.
- `Mutation` is not a required check itself. It blocks merges through `CI gate`.
- Only a pull request runs these jobs and the UI mutation jobs, which run beside `UI`'s checks. A master push mutates only in `UI baseline` and `UI baseline sweep` ("The UI"); the weekly full run sweeps instead.
- A job-level `if:` does not relax `needs:`; only `always()` or `!cancelled()` does. That is why the weekly run's `publish` and `deploy-pages` use `!cancelled()` with explicit result checks.

## Configuration

| Setting | Rule |
|---|---|
| `test-runner` | `mtp`. Never `vstest`: it reports a silent 0.00% (ADR 0001) |
| `mutate` | Exclusions listed one by one (ADR 0005) |
| `ignore-methods` | Logging and unreachable throws (ADR 0005) |
| `thresholds` | `break`, `low`, `high` all `100` |
| `reporters` | `dots`, which `scripts/stryker-sweep.sh` shows as a count. Never `progress`: into a pipe it shows nothing until the end |
| `since` | Disabled; read only by a run for changed tests ("Changed tests in CI") |
| `concurrency` | The hosted runner's vCPU count. Raise it only with the runner size: timeouts count as detected and inflate the score |

## The gate

### Why there is no slack

- Thresholds are whole percentages. 99 already lets about 1% of all mutants survive, and that count grows with the codebase.
- The measurement isn't noisy: the known noise sources were removed, and any remaining noise only lowers the score.
- An equivalent mutant has its own route: a suppression plus an ADR 0005 row.

## The weekly full run

`.github/workflows/mutation-divergence.yml` runs weekly on master and on demand, and never gates a merge.

- **Backend:** one job per mutation target, a weekly-only one included, or per shard of a large one ("CI"). Each sweeps at CI concurrency, which fails below the thresholds, and runs the divergence check below. A last job merges their reports.
- **UI:** a full sweep, `.github/workflows/ui-mutation-split.yml`.
- **Publishing:** coverage, the Pages site and the badges, from the merged report.
- **Failures:** `scripts/full-run-report.sh` opens "Full run failed: Weekly full run", assigned to the maintainer, or comments on the open one. A passing run closes it.
- Every master push reports on "Full run failed: CI on master" the same way (`ci.yml`, `report`).

### The divergence check

- Each job also sweeps its files at `--concurrency 1` on the same runner, and fails when the **detected counts** differ. Counted are the mutants valid in both runs; one valid in only one is named and left out (`scripts/tools.sh mutation-report compare`). Each sweep retests its errored mutants; one still errored fails the check.
- **Why counts:** the MTP defect (ADR 0001) keeps killed plus survived constant and moves the split between them, so a single run looks consistent. A score comparison would also fire on ordinary quality changes.
- This is the only place a measurement-affecting flag is passed.

### When to run it by hand

Run it from the Actions tab after:

1. A Stryker upgrade.
2. A significant change in the shape of the test suite: the defect depends on test shape, not on version.

Don't reach for these:

- Stryker's documented cross-check (coverage analysis off) does not detect the defect.
- Don't bisect a score change file by file: single-file runs lose kills upstream.
- A failure is a measurement problem. Investigate it; don't rerun until it's green.

## A survivor that only appears after a query-filter mutant

- EF caches compiled queries per process, and one test host serves many mutants. A query compiled while a `HasQueryFilter` mutant was active keeps the mutated filter, so later mutants survive in some runs and not others.
- Fix it in the test: an assertion that doesn't depend on the filter reads through `IgnoreQueryFilters()`. A fresh EF service provider per test also fixes it, but was rejected as far too slow.

## Publishing

- `scripts/tools.sh mutation-report` (`src/Anichron.Tools/Reports`, its usage lists the commands) refuses a bad measurement instead of returning a number: a missing or malformed report, partial thresholds, no detectable mutants, or pending or errored mutants. Each project's artifact name and download layout live in `src/Anichron.Tools/Stryker/ProjectReports.cs`.
- `scripts/publish-badges.sh` adds the badges to the orphan `badges` branch, from the weekly full run on master. It keeps the last good badge when the payload is invalid, and refuses when origin is unreachable.
- `scripts/assemble-pages.sh` builds the Pages site (`coverage/`, and `mutation/` with `scripts/mutation-viewer.html`). It deletes only a directory that carries its sentinel `.assembled-by-anichron`. Its tests fake every dangerous path, `$HOME` included.

### Why the mutation report is optional

Without a sweep report, coverage still publishes and the landing page says the sweep failed. Failing the publish as well would only block on publishing; the sweep has already failed the run.

### Why it runs before the badge step

`publish-badges.sh` switches the work tree to `badges`, where `scripts/` does not exist. `pages-site/` is gitignored and survives the switch, because the script never runs `git clean`.
