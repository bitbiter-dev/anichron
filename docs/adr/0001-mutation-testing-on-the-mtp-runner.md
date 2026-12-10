# Mutation testing with Stryker.NET on the Microsoft.Testing.Platform runner

Status: accepted

## Decision

Merges are gated on a Stryker.NET mutation score, run with `test-runner: mtp`, although Stryker labels that runner "preview".

## Why

The tests are xUnit v3, which runs out of process. MTP is the only runner, in the only maintained .NET mutation engine, that sees their results.

## Rejected

- **The default `vstest` runner:** it cannot see xUnit v3 failures, so the score reads 0.00% with no error. Upstream has no plan to support xUnit v3 through VSTest.
- **Another .NET mutation engine:** every other one stopped releasing by 2022, and the active Stryker fork is VSTest-only.

## Consequences

- **Never switch back to `vstest`:** the score drops to zero silently.
- The suite runs on the same runner: `global.json` selects MTP for `dotnet test`, so a test the suite passes is the test Stryker sees.
- MTP has an open upstream defect that under-reports kills at concurrency above 1. It keeps killed plus survived constant, so a single run looks consistent.
- The defect depends on test shape, not version, so a version pin does not guard it. The weekly divergence check does (`docs/mutation-testing.md`).
