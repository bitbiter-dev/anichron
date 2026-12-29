# One PR in CI at a time; full runs weekly

Status: accepted (decided on #536 and #537)

## Decision

- **Landing:** agents land their own PRs through `scripts/land.sh`, under a lock shared by every worktree on the machine. It merges master, pushes, marks the PR ready once the draft's own runs on the pushed head exist, waits for its CI and CodeQL runs and every required check, and squash-merges without the maintainer's confirmation.
  - The one exception: Renovate's routine PR merges itself, and the maintainer merges its others (ADR 0024).
  - Waiting landings are served by when their work started, not by arrival; work labelled `skips-queue` goes first (`Anichron.Tools.Processes.TurnOrder`).
- **A failed job ends the landing, not its run:** `land.sh` stops at the first one that gates (`AwaitedWorkflows.StopsTheLanding`) and frees its turn, and the CI and CodeQL runs go on to their end. Every other stop that makes the PR a draft again cancels them.
- **Resuming:** a landing stopped after its head passed leaves the PR ready. Run again with nothing to merge in or push, it merges on that pass, since marking the PR ready again would start a new run.
  - A head passed only when its newest ready CI run and its newest ready CodeQL run both ended in success, besides the required checks.
- **Required checks:** `CI gate`, `CodeQL` and both `Analyze` jobs of the CodeQL workflow, which the gate's `needs` cannot reach.
- **Drafts:** a draft PR runs no CI or CodeQL job. Its gate job passes under the name `Draft, no CI`, so a commit has no `CI gate` until its ready run reports one.
  - The `Analyze` jobs stay a matrix: skipped, it reports under its unexpanded name, which is not a required one.
- **Master:** a push whose tree passed `CI gate` on its PR only publishes images and the UI mutation baseline.
- **Full runs:** the full backend and UI sweeps, the quality reports and the badges run weekly. A failed weekly run or master push opens an issue assigned to the maintainer.
- **Local:** mutation runs locally before landing, under a machine-wide lock. A clean merge of master needs no new run; a resolved conflict in the mutation scope does. The pre-push hook runs only `git lfs pre-push`.

## Why

- **Up-to-date branches make parallel CI waste a run:** two PRs in CI at once means one of them reruns after merging master. Serializing removes that run.
- **A skipped required check counts as passed:** a draft whose gate were skipped would satisfy branch protection on the commit it is later marked ready on.
- **The `CodeQL` check can settle before its run ends,** as `success` or as `neutral`, which counts as passed: only the run and its `Analyze` jobs say whether every language was analysed.
- **The squash merge of an up-to-date head is the tree its CI tested,** so a second full run on master only repeats it.
- **A push before the PR is ready starts full CI once, on the commit it lands:** marked ready first, it starts on the old head too, and the push's runs wait until that one has ended. GitHub may read a push's draft state late, so the landing waits for the draft's runs before it marks the PR ready.
- **Local mutation before landing** keeps each survivor from costing a full CI run.
- **A failed job already decides the landing:** waiting for the rest of the run, mostly mutation, only holds up the landings behind it. The run still goes on, so one round shows everything that fails.

## Rejected

- **Cancelling the run after a failed job:** a second problem it would have shown costs another round, and a cancelled UI mutation run leaves no result to start from.
- **Turning off the up-to-date requirement:** PRs could merge in parallel, but master would catch conflicts between them only after the merge.
- **Mutation only in CI:** saves local time, but every survivor costs another full run.
- **Cancelling a draft's run instead of skipping it:** a cancelled run still bills the minutes it ran.
- **Marking the PR ready first and force-cancelling the old head's runs:** it still starts runs only to cancel them.
- **Cancelling from the workflow:** jobs that run a PR's code would need `actions: write`, and it would miss a landing stopped by a signal or its timeout.
- **A merge queue:** not offered for a repository owned by a user.

## Consequences

- PRs land one after another; each waits for the one in CI before it.
- A change that weakens the tests of a file nobody touched is caught by the weekly run, after the merge, unless its PR mutated the whole scope.
- The jobs a failed landing leaves running compete with the next landing's for GitHub's runners.
- Landing a PR again before its failed run ended replaces that run, and what it had yet to show.
- Badges and the Pages reports change weekly, not on every merge.
- A draft's run still bills its gate job.
- A passed PR can sit ready outside the lock, so a push to it starts CI unlocked. Only the landing convention keeps others from pushing it; the cost is one extra run.
