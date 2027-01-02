# UI mutation scope: logic in `.ts`, views out

Status: accepted

## Decision

StrykerJS mutates the UI's logic (`.ts` under `src/Anichron.UI/src/`) at 100%. Views (`.tsx`) are out, except the route tree. Anything in scope that survives is a missing test.

## Why

- Branching is kept out of views, so leaving them out loses no logic:
  - Logic, hooks included, lives in `.ts`.
  - dependency-cruiser forbids `.ts` importing `.tsx` (`logic-imports-no-views`).
  - ESLint caps `.tsx` at `complexity` 4 and `max-depth` 2.
- Views are still tested through seam 2. That just doesn't count toward the score.

## Rejected

- **Mutating views too:** their mutants are mostly markup. Killing them pins structure, while the UI's tests assert what the user sees.
- **A `router.ts` excepted from `logic-imports-no-views`:** the rule holds with no exception; the route tree is `router.tsx`, brought back into scope by path.

## Scope (`mutate` in `src/Anichron.UI/stryker.config.json`)

Starts from `src/**/*.ts`. Every other entry is listed here, and `scripts/ui-mutation-guard.sh` fails on one that is not.

| Entry | Why |
| --- | --- |
| `src/app/router.tsx` | Brought back in: the route tree's paths and parent links are logic, and seam 2 kills their mutants |
| `!src/**/*.test.ts` | Tests |
| `!src/**/*.d.ts` | No runtime code |
| `!src/test/**` | Test support (ADR 0005, rule 4) |
| `!src/i18n/locales/**` | Catalogs are data |
| `!src/api/generated/**` | Generated (ADR 0005, rule 1) |

The service worker needs no entry: its routes (`src/app/app-shell.ts`) and its entry (`src/app/sw.ts`) are mutated like any `.ts`.

### Individual sites (`// Stryker disable`)

Rows are kept as in ADR 0005, naming the file instead of the type, with its proof: no input tells the mutant apart, and no rewrite removes the branch. `scripts/ui-mutation-guard.sh` checks only that the file is named.

| File | Site | Proof |
| --- | --- | --- |
| `src/features/on-this-day/day.ts` | `recentMemoryOf`'s filter (`ObjectLiteral`) | Without it the search also reads every other query's data, but only a `Day` or a recent day carries a `date`. A `Day` for the date sends `loadStory` down the day branch, so the search never meets one. `loadStory` cannot name the tray's own queries, whose windows need the signed-in user's today. |
| `src/features/on-this-day/day.ts` | `pictureDecoded`'s `url ?? ''` (`StringLiteral`) | A memory without a thumbnail has no decoded picture. Any fallback key reads no query, because `pictureQuery` keys are only the URLs the landing asked for, and those are never empty or Stryker's text. |
| `src/features/on-this-day/transitions.ts` | `close`'s claim on the closing picture: its rank and kind (`StringLiteral`) | The claim is made only for a picture already downloaded. Rank orders downloads still to come and kind is read only when a download starts, so any rank or kind keeps the same source wanted until it has shrunk. |
| `src/shared/use-drag-select.ts` | `follow`'s `index === current.last` (`ConditionalExpression`) | It skips painting the row already painted; painting it again sets the same selection, so nothing a user sees differs. |
| `src/shared/use-drag-select.ts` | the `touchmove` listener's `{ passive: false }` (`ObjectLiteral`) | jsdom treats an omitted `passive` as false, so the empty options behave the same there; only a browser defaults a window `touchmove` to passive. `passive: true` is killed. |
| `src/features/on-this-day/use-today.ts` | the new day's `to: '.'` (`StringLiteral`) | TanStack Router reads an empty `to` as `'.'` (`router-core`'s `buildLocation`), so the mutant navigates to the same place. The navigation must keep the current screen, which only `'.'` names, and `to` is required by its type. |
| `src/shared/use-count.ts` | `next`'s `last + 1` (`ArithmeticOperator`) | The count is only a React key, new on each opening or press: Add folder's form starts empty, a work item's closed card opens again, the Animations sample replays. Counting down gives a new key every time as counting up does. A toggle has the same equivalent in its seed, and a clock collides within one tick. |
| `src/features/settings/use-language-choice.ts` | `system()`'s `'system'` (`StringLiteral`) | It is only the System option's value in the Language select, read back by the same hook. Any string that is no language tag keys it the same, and the empty string the mutant makes is one. |
| `src/api/admin/workers.ts` | `workersQuery`'s `queryKey` (`ArrayDeclaration`, `StringLiteral`) | Only `workersQuery` takes this key, for the hub and the Work queue alike; nothing writes or invalidates it, and no other query's key equals it or starts with it, so any key the mutants make caches the same one query. |
| `src/features/admin/work-queue/schedule.ts` | `schedulesKey` (`BlockStatement`, `ArrayDeclaration`, `StringLiteral`) | As `workersQuery`'s: the Schedules query and the interval editor's update both take this key, and no other query's key equals it or starts with it. |
| `src/features/admin/work-queue/use-schedule-editor.ts` | `replaced`'s `list?.map` (`OptionalChaining`) | The editor opens only from a row of the loaded Schedules query, which stays mounted under it, so the cached list is never absent when a save lands. |
| `src/shared/ui/tv.ts` | `scale`'s `?? []` (`ArrayDeclaration`) | `tokens.css` declares every scale `scale` is asked for, so `match` never returns null and the fallback is never read. It only satisfies `match`'s type: lint bans a non-null assertion, and `matchAll` throws at import on the flags mutant, which no test can then kill. |

## The runner

A mutant runs its hinted killer first: `stryker.config.json`'s `testRunner` is `stryker/killer-first.ts`, a plugin wrapping the Vitest runner through StrykerJS's public `mutantRun`. The `UiMutation` tool writes the hints; the plugin only looks them up (`docs/mutation-testing.md`, "The UI").

- **Why:** a mutant's covering set runs shuffled with bail, so a widely covered mutant ran most of the suite before its killer. Only a hinted kill short-cuts, so the gate's verdicts are unchanged.
- **Rejected:** the logic as a hunk of the Vitest runner's patch (untested code in `dist/`, re-made on every upgrade); a Vitest sequencer ordering files (it sees no stable mutant key, and gains less); an upstream request.

Mutant runs share a kept worker: the pool in `stryker/kept-threads.ts`, over Vitest's public `pool` API, keeps one worker thread between runs, and the runner's patch calls the pool's policy through thin hunks (`docs/mutation-testing.md`, "The UI").

- **Why:** every run started a new worker, a fixed cost per mutant. StrykerJS already says when a run needs a fresh one (`reloadEnvironment`), and the policy honours it.
- **Rejected:** a `pnpm patch` on Vitest's pool chunk (untested, on a hashed chunk); the killer-first wrapper reaching into the runner's private state; owning a copy of the runner; recycling after a fixed run count (heap grows with tests, not runs); a kept fork (Vitest's `forks` pool runs this suite slower than `threads`, which mutant runs already used).

A mutant run fails the passed tests of the file an unhandled error came from, as `vitest run` fails (the policy's `unhandledErrors`). A kept-worker run failed only that way runs again on a fresh worker, whose result stands: the previous mutant's late rejection can land in it. An error no passed test takes stays a `RuntimeError`.

## Consequences

- A view that needs a branch, computed value or timer gets a hook in `.ts`.
- An equivalent mutant is rewritten away before it is suppressed.
- The setup is guarded like the backend's; the rules are in the header of `scripts/ui-mutation-guard.sh`, the wrapped runner and its hints file included.
- Pull requests run incrementally against their own newest run, else master's baseline, which every green master push publishes (`docs/mutation-testing.md`, "The UI"). A mutant keeps its result while its code and covering tests are unchanged.
- A PR run and a full sweep split into as many shards of whole files as the shard cap needs, and the gate reads their merged report, never a shard's own score (`docs/mutation-testing.md`, "The UI"). `--mutate` narrows only a shard, to whole files in scope, and a wall-clock timeout's re-run, to its span; a master push's incremental run stays single.
- A changed measurement setup stays incremental in the PR; the master push re-measures every mutant. Each PR run's artifact names the commit and setup it measured (`docs/mutation-testing.md`, "The UI"). What that cannot see, the weekly full run catches (`docs/mutation-testing.md`, "The UI").
- A sweep that leaves a mutant undetected keeps its result as the red baseline (`GLOSSARY.md`). Master pushes start from it and stay red until nothing is undetected; no pull request starts from it, so one that fixes the survivor may not prove it in its own CI.
- `src/shared/ui/tv.ts` may build at module scope: views call `tv(...)` at import, so its mutants are static however it is written.
