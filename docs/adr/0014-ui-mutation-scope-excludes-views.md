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
| `src/shared/use-select-all.ts` | the asked numbers' first value (`ObjectLiteral`) | They are read only by the Select all dialog, which renders nothing until the first ask, and the ask sets both. No rewrite drops the value: the state needs one before that first ask. |
| `src/features/admin/user/use-folders.ts` | `adding.open`'s `openings + 1` (`ArithmeticOperator`) | The count is only Add folder's React key. Counting down gives a new key on every opening as counting up does, so each opening shows an empty form either way. Any key that changes per opening has the same mutant, and the form needs one to start empty. |
| `src/features/settings/use-animation-preview.ts` | `open`'s `++openings.current` (`UpdateOperator`) | The key is only compared for identity and used as a React key. Counting down from 0 gives a new value on every replay as counting up does, so no replay can tell them apart. |
| `src/features/settings/use-language-choice.ts` | `system()`'s `'system'` (`StringLiteral`) | It is only the System option's value in the Language select, read back by the same hook. Any string that is no language tag keys it the same, and the empty string the mutant makes is one. |
| `src/api/workers.ts` | `workersQuery`'s `queryKey` (`ArrayDeclaration`, `StringLiteral`) | Only `workersQuery` takes this key, for the hub and the Work queue alike; nothing writes or invalidates it, and no other query's key equals it or starts with it, so any key the mutants make caches the same one query. |
| `src/features/admin/work-queue/schedule.ts` | `schedulesKey` (`BlockStatement`, `ArrayDeclaration`, `StringLiteral`) | As `workersQuery`'s: the Schedules query and the interval editor's update both take this key, and no other query's key equals it or starts with it. |
| `src/features/admin/work-queue/use-schedule-editor.ts` | `replaced`'s `list?.map` (`OptionalChaining`) | The editor opens only from a row of the loaded Schedules query, which stays mounted under it, so the cached list is never absent when a save lands. |
| `src/features/admin/work-queue/use-shown.ts` | `show`'s `+ 1` (`ArithmeticOperator`) | The count only makes each press's card key new, so a closed card opens again. Counting down makes new keys just the same. A toggle has the same equivalent in its seed, and a clock collides within one tick. |

## Consequences

- A view that needs a branch, computed value or timer gets a hook in `.ts`.
- An equivalent mutant is rewritten away before it is suppressed.
- The setup is guarded like the backend's; the rules are in the header of `scripts/ui-mutation-guard.sh`.
- Pull requests run incrementally against their own newest run, else master's baseline, which every master push publishes (`docs/mutation-testing.md`, "The UI"). A mutant keeps its result while its code and covering tests are unchanged.
- A large PR run and every full sweep are split into two shards of whole files, and the gate reads their merged report, never a shard's own score (`docs/mutation-testing.md`, "The UI"). `--mutate` narrows only there, to whole files in scope; a master push's incremental run stays single.
- A changed measurement setup stays incremental in the PR; the master push re-measures every mutant. Each PR run's artifact names the commit and setup it measured (`docs/mutation-testing.md`, "The UI"). What that cannot see, the weekly full run catches (`docs/mutation-testing.md`, "The UI").
- `src/shared/ui/tv.ts` may build at module scope: views call `tv(...)` at import, so its mutants are static however it is written.
