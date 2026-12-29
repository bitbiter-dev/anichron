# Interaction state reaches a look only through the style function

Status: accepted (decided on #1016)

## Decision

- **A component's focused, hovered, pressed and selected looks come only from its `tv` style function's variants,** fed the state React Aria reports, or `useFocusRing` and `usePress` on a plain element. No class reads React Aria's state attributes or a hover or focus pseudo-class, and no stylesheet selects them.
- **One exception:** whether the app draws focus rings at all is no component's state (`docs/architecture/ui-design-system.md`, "Motion and focus"). The design page runs without that rule, so a pinned ring always shows there.
- **The design page renders the real component** and pins the state it shows through `Pinned` (`src/design/Pinned.tsx`). The component merges the pin into its state with `usePinned` (`src/shared/ui/pinned.ts`); without the provider the state is unchanged.
- **Selected is never pinned:** every selected look is reachable through a real prop.
- **The guards:** `interaction` and the `src/design/**` rules in `eslint.config.js`, and the stylesheet check in `lint/guards.test.ts`. `src/design/pinned.test.tsx` checks each pinned entry against the component under the real input.

## Why

- One source of state lets the page draw the real component in any state, so a structural change to a component shows on the page with no edit to it.
- A style that read an attribute or pseudo-class could not be pinned: React Aria and the browser own them.

## Rejected

- **A stateless face per component,** rendered by the component and the page: it splits every component in two and still leaves the outer React Aria element copied.
- **Styles reading React Aria's attributes,** with the page calling exported style functions on its own markup: the markup is a copy that drifts from the app.
- **A `pinned` prop on each component:** a design-only input on the app's props.

## Consequences

- A component the page shows in an interaction state calls `usePinned` with its part (`Part` in `pinned.ts`), and its entry joins `src/design/pinned-entries.tsx`.
- A style function is exported only for the app's own callers.
- A view that draws a pinned state, through `usePinned` or a prop the page feeds from a pin, is a base component in `src/shared/ui/` or `src/app/`: `pinned-entries.tsx` reaches no feature (`pins-reach-no-feature`).
- A feature's view the page shows without one stays in its feature: the page imports it there and reaches only the feature's view files, each a capitalised `.tsx` that exports no hook (`design-reaches-only-feature-views`; the hook guard in `eslint.config.js`). Both rules are in `.dependency-cruiser.cjs`, shown failing by `lint/design-reach.test.ts`.
- A state no input reaches in the app has no entry: the number field's stepper focus, and a modal at rest.
