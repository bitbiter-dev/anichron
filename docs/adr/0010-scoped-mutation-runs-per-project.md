# Mutation runs go one project at a time, against its own tests

Status: accepted

## Decision

- Stryker runs over one mutation target project at a time, never over the solution. The targets are the projects where `IsMutationTarget` is `true` (`Directory.Build.props`; `scripts/mutation-targets.sh`). A weekly-only one is mutated only by the weekly full run and when asked for (ADR 0028).
- Each run mutates `Anichron.<X>` against only its own unit test project, `Anichron.<X>.Tests.Unit`. `scripts/stryker-sweep.sh` is the only place that sets this up: it runs Stryker from the project's folder with `--test-project` and a solution of only those two projects.
- CI's pull request runs, the weekly full run and the local runs (`scripts/mutation-changed.sh`, `--all` for the full sweep) all go through it.
- CI splits a run that mutates more source lines than the limit in `RunShards.cs` into shards of whole files, one job each, every shard still one project against its own tests. A local run is never split.

## Why

- **Per-test coverage capture runs every test of every test project it is given,** before the `--mutate` filter applies. Over the solution, each project's run captured all of them.
- **A mutant also ran the covering tests of other projects,** many of them slow ones that build a fresh EF model, and those tests rarely killed a mutant its own project's tests let survive.
- **A project's own tests are where its behaviour is specified.** A mutant only another project's tests can kill is a missing test in its own project.
- **A large project's run is the pull request's longest wait,** and grows with the project; shards bound it. One limit in source lines fits every project, one in mutants does not: a mutant's cost differs too much between them.
- **Stryker builds the whole solution it is given,** and every run and shard repeats that build before its first mutant.

## Rejected

- **Solution mode with `coverage-analysis: all`:** every mutant then runs every test.
- **Balancing the shards by an earlier report's mutants,** as the UI does: a little evener, but the backend publishes no baseline, and a stale or missing one would need the source lines anyway.
- **One build handed to the shards:** Stryker starts its own build of its solution, with no option to skip it.

## Consequences

- A change touching three projects runs Stryker at least three times.
- Each shard repeats the build, the initial test run and the coverage capture, so a split run takes more runner time for a shorter wait.
- No single shard's result is the project's: the gate reads the merged report, and the merge refuses a file that a run had to mutate and left out (`PlannedRuns.cs`).
- Shards are balanced by lines, so their work can differ. `Mutation` compares their covering tests, which do not depend on the runner as time does, and only warns (`ShardEvenness.cs`).
- A project without a `<Name>.Tests.Unit` cannot be a mutation target: the sweep refuses it.
- A test in one project no longer counts towards another project's score. The integration and architecture tests count towards none.
- `mutation-guard.sh` allows `--test-project` and `dotnet stryker` only in `stryker-sweep.sh`.
