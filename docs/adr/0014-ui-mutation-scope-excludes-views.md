# UI mutation scope: logic in `.ts`, views out

Status: accepted

## Decision

StrykerJS mutates the UI's logic (`.ts` under `src/Anichron.UI/src/`) at 100%. Views (`.tsx`) are out, except the route tree. Anything in scope that survives is a missing test.

## Why

- A view's mutants are mostly markup. Killing them pins structure, while the UI's tests assert what the user sees.
- Branching is kept out of views instead:
  - Logic, hooks included, lives in `.ts`.
  - dependency-cruiser forbids `.ts` importing `.tsx` (`logic-imports-no-views`).
  - ESLint caps `.tsx` at `complexity` 4 and `max-depth` 2.
- Views are still tested through seam 2. That just doesn't count toward the score.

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

A directive needs a row naming its file and the ADR 0005 proof: no input tells the mutant apart, and no rewrite removes the branch.

| File | Site | Proof |
| --- | --- | --- |
| `src/features/on-this-day/day.ts` | `storySearch` (`BlockStatement`, `ObjectLiteral`) | The router keeps the root's parsed search, so the story reads `year` whatever the validator returns, and `startGroup` opens any unknown year at the first group. TanStack types a route's search only through `validateSearch`, so every form of it keeps the same equivalent mutants. |
| `src/features/on-this-day/day.ts` | `recentMemoryOf`'s filter (`ObjectLiteral`) | Without it the search also reads every other query's data, but only a `Day` or a recent day carries a `date`. A `Day` for the date sends `loadStory` down the day branch, so the search never meets one. `loadStory` cannot name the tray's own queries, whose windows need the signed-in user's today. |
| `src/features/on-this-day/day.ts` | `pictureDecoded`'s `url ?? ''` (`StringLiteral`) | A memory without a thumbnail has no decoded picture. Any fallback key reads no query, because `pictureQuery` keys are only the URLs the landing asked for, and those are never empty or Stryker's text. |
| `src/features/on-this-day/transitions.ts` | `close`'s claim on the closing picture: its rank and kind (`StringLiteral`) | The claim is made only for a picture already downloaded. Rank orders downloads still to come and kind is read only when a download starts, so any rank or kind keeps the same source wanted until the shrink lands. |
| `src/shared/use-drag-select.ts` | `follow`'s `index === current.last` (`ConditionalExpression`) | It skips painting the row already painted; painting it again sets the same selection, so nothing a user sees differs. |
| `src/shared/use-drag-select.ts` | the `touchmove` listener's `{ passive: false }` (`ObjectLiteral`) | jsdom treats an omitted `passive` as false, so the empty options behave the same there; only a browser defaults a window `touchmove` to passive. `passive: true` is killed. |
| `src/features/on-this-day/use-today.ts` | the new day's `to: '.'` (`StringLiteral`) | TanStack Router reads an empty `to` as `'.'` (`router-core`'s `buildLocation`), so the mutant navigates to the same place. The navigation must keep the current screen, which only `'.'` names, and `to` is required by its type. |
| `src/features/on-this-day/use-story.ts` | `subscribe`'s initial `sync()` (`CallExpression`) | Needed in production when proxy queries are pre-cached (e.g. on return navigation): `staleTime: Infinity` means no cache event fires for already-cached data, so only the initial sync processes them. Tests always go through MSW async fetches, so the cache subscription fires sync before `shown()` resolves either way; no seam-2 observation can tell the initial from the deferred call. |
| `src/features/settings/use-year-transition-toggle.ts` | `onError`'s `invalidateQueries` options (`ObjectLiteral`, `ArrayDeclaration`) | The settings page has only one active query (`['preferences']`). An empty key filter or an empty array key both match it via React Query's prefix matching, so `invalidateQueries({})` and `{ queryKey: [] }` trigger the same GET; no test can distinguish a filtered from an unfiltered invalidation. |
| `src/features/settings/use-language-radios.ts` | `system()`'s `'system'` (`StringLiteral`) | It is only the System option's value in the radio list, read back by the same hook. Any string that is no language tag keys it the same, and the empty string the mutant makes is one. |
| `src/shared/language.ts` | `apply`'s `changes.notify()` (`CallExpression`) | `apply` always calls `i18n.changeLanguage` next, which emits `languageChanged` even for the same language. Its one subscriber, the Settings radio list, also uses `useTranslation`, so that event re-renders it and it reads `get()` again. The subscription stays because `useSyncExternalStore` is how a view reads a choice (`ThemeChoice`). |
| `src/features/work-items/use-workers.ts` | `useWorkers`'s `queryKey` (`ArrayDeclaration`, `StringLiteral`) | Only the Workers section reads, writes or invalidates this key, and no other query's key equals it or starts with it, so any key the mutants make caches the same one query. |
| `src/features/work-items/use-schedules.ts` | `schedulesKey` (`BlockStatement`, `ArrayDeclaration`, `StringLiteral`) | As `useWorkers`'s: the Schedules query and the interval editor's update both take this key, and no other query's key equals it or starts with it. |
| `src/features/work-items/use-schedule-editor.ts` | `replaced`'s `list?.map` (`OptionalChaining`) | The editor opens only from a row of the loaded Schedules query, which stays mounted under it, so the cached list is never absent when a save lands. |
| `src/features/work-items/use-shown.ts` | `show`'s `+ 1` (`ArithmeticOperator`) | The count only makes each press's card key new, so a closed card opens again. Counting down makes new keys just the same. A toggle has the same equivalent in its seed, and a clock collides within one tick. |

## Consequences

- A view that needs a branch, computed value or timer gets a hook in `.ts`.
- An equivalent mutant is rewritten away before it is suppressed.
- The setup is guarded like the backend's: thresholds 100, the Vitest runner, no `ignoreStatic`, the static-leaks reporter loaded, `--force` only in `scripts/ui-mutation-changed.sh`.
- Pull requests run incrementally against master's baseline, which every master push publishes: a tested push promotes its PR's file. A mutant keeps its result while its code and covering tests are unchanged. A changed measurement setup stays incremental in the PR; the master push re-measures every mutant. What that cannot see, the weekly full run catches (`docs/mutation-testing.md`, "The UI").
- `src/shared/ui/tv.ts` may build at module scope: views call `tv(...)` at import, so its mutants are static however it is written.
