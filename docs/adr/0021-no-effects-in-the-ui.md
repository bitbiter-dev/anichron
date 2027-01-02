# No effects in the UI

Status: accepted (decided on #633)

## Decision

- **The UI has no effects.** React's effect hooks are banned in `src/Anichron.UI`, with no exemptions, the design page included.
- **The guard** is the `effects` entry of `no-restricted-imports` and `no-restricted-syntax` in `eslint.config.js`. Its message says where each kind of work goes; `lint/guards.test.ts` pins it.
- **The store contract** holds for every store that replaces an effect:
  - It is created once per mount, in a `useState` initialiser, and read through `useSyncExternalStore`.
  - Its `subscribe` starts only the work its state needs and stops it on the last unsubscribe.
  - A value from render (a count, a cursor) reaches it through a `subscribe` keyed on that value, never by writing the store during render.
  - A `subscribe` keyed on a value listens to no input: a render while an event is delivered replaces its listeners, and they miss that event. Input belongs in a `subscribe` that stays for the mount.
  - The latest query state comes from its own observer on the same query (`InfiniteQueryObserver`), read when an event fires.

## Why

- **Agents write this UI.** An effect added "just in case" is easy to write and hard to trace: one that runs after every render hides what it waits for.
- **`eslint-plugin-react-hooks` catches neither** a missing dependency list nor an effect that runs after every render.
- **Each kind of work already has a primitive** in React or TanStack Query. One contract for stores keeps the guard's shape: one home per kind, and a guard that points to it.

## Rejected

- **Moving each effect as it is into a `subscribe` or `main.tsx`:** the same mechanism under a worse name.
- **A narrow ban with sanctioned homes for effects:** agents route around the list, and effects stay where a better tool exists.
- **Fixing the effects without a guard:** nothing stops the next one.
- **A `useMountEffect` escape hatch:** a need for one goes through the design process.
- **TanStack Query's `streamedQuery`** for the work queue's stream: experimental, and it accumulates chunks rather than resuming from `Last-Event-ID`.

## Consequences

- Work that outlives the app's render belongs to `startApp`, which `main.tsx` and `renderApp` both call, so tests stop it on unmount.
- A store's teardown is tested directly (seam 3) where a screen cannot show it, such as an aborted stream or a cleared timer.
- A new need that none of the homes fits is an objection on its issue, not a suppression.
