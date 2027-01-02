# Renovate lands routine dependency updates

Status: accepted (decided and designed on #658)

## Decision

- **Renovate drives version updates,** self-hosted: `.github/workflows/renovate.yml` runs it on a schedule with a token from a GitHub App installed only on this repository. Its rules are in `renovate.json5`.
- **One routine PR** carries the patch and minor updates of the test and lint tools `renovate.json5` lists. It merges itself through GitHub auto-merge once every required check passes (ADR 0020). It is the one PR that merges without anyone starting it (amends ADR 0020).
- **One needs-review PR** carries every other patch, minor and digest update: what an image ships or its build runs, and the GitHub Actions. The maintainer merges it.
- **Actions are pinned** to a commit, with the version in a comment that Renovate keeps current.
- **Majors wait** for approval on the Dependency Dashboard, and never merge themselves. The .NET platform majors come as one PR, without approval, because a framework major needs the `TargetFramework` changed by hand.
- **Analyzers** get their own PR, which never merges itself.
- **Held packages** (the `renovate.json5` rule that disables `dotnet-stryker`) move only by hand, after the procedure in `docs/mutation-testing.md`, "When to run it by hand".
- **Lock files:** every Renovate branch runs `dotnet restore src --force-evaluate`, and a branch that moves Node also refreshes `pnpm-lock.yaml`.
- **The Node pins** (Dockerfile `FROM`, `.nvmrc`, `devEngines`) are one dependency on the Docker image's versions, so they move in one commit.
- **Security:** Renovate's `vulnerabilityAlerts` opens the fixes, outside the schedule and the release age; only a listed tool's patch or minor fix merges itself. Dependabot keeps its alerts and opens no PRs. GitHub raises no alert for a pinned action, so its fix comes with the needs-review PR.

## Why

- **Dependabot could not keep one PR mergeable:** it left the lock files of projects that reach a package through a project reference stale, rebased only on conflict and stopped after anyone else pushed, could not refresh the npm group, opened duplicates, and has no automerge.
- **Analyzers fail differently:** a runtime bump breaks the build through an API change; an analyzer bump reports new diagnostics against unchanged code, which `TreatWarningsAsErrors` turns into errors. In one PR with runtime bumps, an analyzer bump keeps them from merging (#187).
- **Self-hosted, because** the hosted app runs no `postUpgradeTasks` on the free plan, and so cannot regenerate the lock files.
- **An App token, because** pushes made with `GITHUB_TOKEN` start no CI.
- **The pins as one dependency, because** native managers read Node from different sources, so the pins drift apart.
- **A list of what merges itself, not of what doesn't,** so a new package is reviewed until someone decides otherwise. A compromised release can pass CI and the release age, and `edge` ships every master push.
- **`vitest` is not on the list,** because `vite.config.ts` loads it, so it runs in the API image's build.
- **Commits, not tags, because** an action's owner, or whoever takes over the account, can move a tag, and some jobs hold the Docker Hub token or the App's key.

## Rejected

- **Keeping Dependabot with a fixer workflow:** fixes the lock files, but Dependabot stops rebasing after the fixer's push, and the other gaps remain.
- **The hosted Renovate app:** no runner to maintain, but no `postUpgradeTasks` and no control over the tool versions.
- **Renovate without automerge, landed by an agent through `land.sh`:** one merge path, but an agent session every week for a PR that needs no judgement.
- **Native managers for each Node pin, grouped:** `pnpm-lock.yaml` would follow `devEngines`, but the Dockerfile could move to a Node release whose image isn't published yet.

## Consequences

- actionlint knows an action's inputs only by tag, so `scripts/actionlint.sh` lints the workflows with each pin read as its major tag, or as the newest major actionlint knows, names the actions it doesn't know, and fails on a pin it can't read.
- While a Renovate PR is open, every master push rebases it and starts a full PR run outside the land lock. A collision with a landing agent costs one rerun.
- A merged Renovate PR that changes the UI measurement setup (`docs/mutation-testing.md`, "The UI"), such as a test-toolchain version, makes that master push re-measure every UI mutant; any other bump stays incremental.
- Repository auto-merge is on. Only Renovate turns it on for a PR; `land.sh` merges without it.
- The App's private key is an Actions secret.
- Docker Hub refuses an anonymous caller its later pages of tags, and Renovate then drops the release times of all of them, so updates stay pending: `RENOVATE_DOCKER_MAX_PAGES` in `renovate.yml` stops before.
- An image whose registry gives no release time needs the `timestamp-optional` rule in `renovate.json5`.
- `engines` and a framework major's `TargetFramework` stay hand edits.
- Renovate's restore runs on the newest .NET SDK, since its `dotnet` constraint takes only an exact version. A lock file entry that depends on the SDK would differ from CI's.
