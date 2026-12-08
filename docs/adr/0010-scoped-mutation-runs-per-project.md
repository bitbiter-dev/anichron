# Mutation runs go one project at a time, against its own tests

Status: accepted

## Decision

- Stryker runs once per mutation target project, never once over the solution. The targets are the projects where `IsMutationTarget` is `true` (`Directory.Build.props`; `scripts/mutation-targets.sh`).
- Each run mutates `Anichron.<X>` against only its own unit test project, `Anichron.<X>.Tests.Unit`. `scripts/stryker-sweep.sh` is the only place that sets this up: it runs Stryker from the project's folder with `--test-project`.
- CI's pull request runs, the weekly full run and the local runs (`scripts/mutation-changed.sh`, `--all` for the full sweep) all go through it.

## Why

- **Per-test coverage capture runs every test of every test project it is given,** before the `--mutate` filter applies. Over the solution, each project's run captured all of them.
- **A mutant also ran the covering tests of other projects,** many of them slow ones that build a fresh EF model, and those tests rarely killed a mutant its own project's tests let survive.
- **A project's own tests are where its behaviour is specified.** A mutant only another project's tests can kill is a missing test in its own project.

## Rejected

- **Solution mode with `coverage-analysis: all`:** every mutant then runs every test.
- **Splitting one project's mutants over parallel jobs:** it shortens the wait but adds the fixed cost (build, initial run, coverage capture) to every job.

## Consequences

- A change touching three projects runs Stryker three times.
- A project without a `<Name>.Tests.Unit` cannot be a mutation target: the sweep refuses it.
- A test in one project no longer counts towards another project's score. The integration and architecture tests count towards none.
- `mutation-guard.sh` allows `--test-project` and `dotnet stryker` only in `stryker-sweep.sh`.
