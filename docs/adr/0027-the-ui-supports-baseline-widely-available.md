# The UI supports Baseline Widely available

Status: accepted (decided and designed on #938)

## Decision

- **The supported browsers are Baseline Widely available:** the browserslist query in `src/Anichron.UI/package.json` is the only place that set is written. The JS build, the CSS minify pass, `eslint-plugin-compat` and the floor e2e run read it.
- **Firefox for iOS is supported too:** its current version, on any iOS version the Safari floor allows. No query names it, because iOS supplies its engine.
- **Full fidelity at the floor:** the whole app works and looks right at the lowest version of each browser the query resolves to, and in Firefox for iOS as above. Below that nothing is promised, and nothing tells the user.
- **The gates:**
  - `eslint-plugin-compat` flags a browser API newer than the floor, in production code.
  - `tsconfig.app.json`'s `lib` refuses an ECMAScript built-in the floor lacks. It cannot read the query, so it is worked out from the floor whenever it changes: each sub-lib whose every member the floor has.
  - The build lowers syntax and CSS.
  - The `chrome-floor` Playwright project runs the whole e2e suite on Chrome for Testing at the floor and fails on any uncaught page error.
  - The hands-on "Browser floor" area looks at every screen in real iOS Safari at the floor, on a simulator (`scripts/floor-simulator.sh`), before each release (`docs/releasing.md`, "Prerequisites").
  - The hands-on "Firefox iOS" area looks at what differs there on an iPhone.
- **Raising the floor is the maintainer's call:** a feature newer than the floor takes one of the three paths in `.claude/docs/design-process.md`, "The browser floor".

## Why

- It fits what the code already needs: `light-dark()` colours and the string-built lookbehind both sit under it.
- The build, the lint and the floor run move forward on their own as `caniuse-lite` and `baseline-browser-mapping` move, with no versions kept by hand.
- It covers most users, older iPhones included.
- The minify pass lowers newer CSS for the floor, so a new CSS feature does not silently break older Safari.
- Firefox for iOS runs on Safari's engine, so the Safari floor holds for it; what differs comes from Firefox's own page scripts, which change with its version and not with iOS.
- A runtime run catches what lints cannot: CSS, and a dependency bump calling an API the floor lacks.

## Rejected

- **`last 2` versions:** it understates what works, and lets older Safari break silently.
- **An explicit wide floor** below `light-dark()` and lookbehind: a lookbehind rewrite, layout fallbacks and old-iOS testing.
- **Older versions of Firefox for iOS:** each brings other page scripts, and no list says which work.
- **Every iPhone Safari check in Firefox for iOS too:** the engine is the same, so most answers would be.
- **A weekly old Firefox/WebKit runtime job:** a hand-kept Playwright-to-browser table, and Playwright's WebKit is not Safari.
- **A weekly automated run on real iOS Safari at the floor:** revisited when a hosted runner's `safaridriver` drives the floor.
  - The hosted runner's `safaridriver`, from a newer Safari, doesn't attach to a simulator at the floor.
  - Appium opens no session there.
  - The Worker runs only on Linux, and hosted Apple-silicon runners have no Docker.
  - macOS runner capacity is short.
- **A paid real-Safari service:** the check takes only free routes.
- **BrowserStack's open-source programme:** it takes only a major iOS version, and needs an account and a secret.
- **Sauce Labs:** its Playwright runs only Playwright's WebKit.
- **A tunnel from a macOS runner to the Linux Compose stack:** an outside service, and it makes the stack public while the run lasts.
- **A mock backend for the Safari run:** no real photos, posters or playback.
- **The Safari run as a required PR check:** too slow and flaky for the gate.
- **A screen for unsupported browsers:** start-up feature detection nobody asked for.
- **`eslint-plugin-es-x`:** it cannot read browserslist, so it would need a second copy of the floor.
- **`eslint-plugin-ecmascript-compat`:** unmaintained, with stale compat data.

## Consequences

- The floor moves with the browserslist data; a bump that raises it past what the code needs fails CI, not the user.
- `lib` does not move with the floor: widening it is a PR under the Definition of Done's `browser-floor` row.
- Chrome at the floor stands in for Safari only partially: the floor's Safari is checked at runtime only by hand, before each release.
- The CSS lowering depends on `build.cssMinify` staying on (`docs/architecture/ui-design-system.md`, "Stack").
- Every e2e spec takes `test` from `e2e/test.ts`, and CI's Chromium job installs the floor Chrome before the suite (`.github/workflows/ci.yml`, `e2e`).
