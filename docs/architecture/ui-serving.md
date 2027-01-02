# UI serving

How the API serves `Anichron.UI` on the same origin as `/api/v1` (ADR 0012). Code: `Anichron.API/Infrastructure/UiServing.cs`, `PrecompressedFiles.cs`, `SecurityHeaders.cs`.

## The image

- The API Dockerfile builds the UI in a Node stage and copies `dist/` to `/app/wwwroot`.
- **Node and pnpm pins move together:**
  - Node: the `FROM` tag, `.nvmrc`, `engines` and `devEngines.runtime.version`; `scripts/node-pins.sh` fails when they part.
  - pnpm: `packageManager` and the Dockerfile's `pnpm@`.
  - Renovate moves each set together, `pnpm-lock.yaml` included (`renovate.json5`). `engines` is a hand edit at a major.
- Without a built UI there is no `wwwroot`: the API works, and every UI path is a `404`. Develop through `pnpm dev`.

## Serving rules

| Request | Response |
|---|---|
| A file under `/assets/` | the file, `immutable` for a year |
| Any other file in the web root | the file, `no-cache` |
| `GET`/`HEAD` of a path without an extension, outside `/api` | `index.html`, `no-cache` |
| An unknown path under `/api` | `404` Problem Details |
| A path ending in `.br` or `.gz`, outside `/api` | `404`, empty body |
| An unknown path with an extension, or another method | `404`, empty body |
| A known `/api` route with the wrong method | `405` |

- The fallbacks are middleware, not `MapFallback`: a catch-all endpoint would answer every method, so a known route could no longer return `405`.
- Every request no route matched, routing's own `405` and `415` included, is answered before authentication (`UnroutedRequests`, ADR 0034), so the fallback authorization policy, a signed-in user, sees only routes.
- `/api` is matched as a path segment (`/apiary` is an app path). A dot in the last segment counts as an extension, so client routes never end in one.
- The web root is read through ASP.NET Core's file provider (ADR 0007).

### Compressed copies

- The UI build writes a brotli (`.br`) and a gzip (`.gz`) copy beside each text file it emits (the `precompressed` plugin in `vite.config.ts`). Nothing is compressed per request.
- For a `GET`/`HEAD` of a file with copies, `PrecompressedFiles` serves the brotli copy when `Accept-Encoding` allows it, then the gzip copy, otherwise the file. It sets `Content-Encoding`, and `Vary: Accept-Encoding` whatever it serves.
- A copy is reached only through that choice, so it never goes out without its `Content-Encoding`; a request naming one is the `404` row above.
- The copy keeps its file's content type and caching row. The static file middleware gives each variant its own `ETag` and answers `HEAD`, conditional requests and `Range` on it.
- `/api` is never compressed.

## The Home Screen files

- `src/Anichron.UI/public/` holds the icons the manifest names, `apple-touch-icon.png` and their source `icon.svg`. Vite copies them unhashed to the web root, so they are served `no-cache`.
- The manifest is built from `src/app/manifest.webmanifest`, with the surface colours filled in (`ui-design-system.md`), to `manifest.webmanifest` in the web root, also unhashed. `pnpm dev` serves it the same way.
- The PNGs are exported from the SVG once and committed through Git LFS, not built. A new icon means exporting all four again: Playwright's Chromium at device scale 1, the SVG in an `<img>` of N × N px, a screenshot of that clip.
- One icon serves iOS and Android. It is opaque and full bleed, with the sun and its reflection inside the centred 80% circle a maskable crop keeps.
- `index.html` links the manifest and the touch icon, with one `theme-color` per colour scheme (the two surface colours). The manifest takes the dark surface.
- **Installing:** only Settings offers it, never a banner. `src/app/install.ts` keeps the browser's install prompt from start-up and decides the offer. The router context carries it as `install`.

## Service worker

- `src/app/sw.ts` builds to `/sw.js` (vite-plugin-pwa in `injectManifest` mode, `vite.config.ts`). It sits in the web root, so it is served `no-cache`, and it is not part of the initial JS.
- `src/app/register-service-worker.ts` registers it only in a production build, through a Trusted Types policy. `pnpm dev` has none.
- **Precached:** the files the plugin's `globPatterns` name, never a compressed copy (`globIgnores`); the precache fetch downloads compressed. The main build emits `theme-init.js`, so the chosen theme survives an offline start.
- **Navigations** to an app page are answered from the precached `index.html`, by the server's fallback rule (`src/app/app-shell.ts`). A change to that rule changes both.
- **Never routed:** every request under `/api`, navigation or not, and every file not precached. They go to the network, and the service worker caches none of them.
- **No media cache.** Media relies on the browser's HTTP cache, where a current proxy URL is `immutable` (`media-reads.md`). The UI requests only the proxy URLs the API listed for the signed-in user, so the cache never shows one user's media to another, and cache limits and videos are not the service worker's concern.
- With no network, the precached frame starts and the start-up refresh fails as unreachable (`StartFailed`).
- `StartFailed` retries the start-up refresh in place, without reloading, on `online`, on becoming visible and on a backoff timer while visible, and waits out `Retry-After` (`start-retry.ts`). Its button reloads the page through `updates.reload`, after a waiting version takes over.
- **Updates:** `register-service-worker.ts` checks for a new version at start and every time the page becomes visible. It offers a version that installed while an older one controls the page, and returns the port the router context carries as `updates`.
- A waiting version never activates by itself. The shell's `UpdateNotice` opens a modal, except while a story is open; Later puts it away until the next start or the page becomes visible again (`update-notice.ts`). Reload (`updates.reload`) posts the take-over message (`take-over.ts`) and reloads once the new version controls the page, or at once when nothing would take it over.

## Security headers

- `UseSecurityHeaders` runs first and sets the headers in `OnStarting`, so every response gets them, errors included.
- Outside `/api`: a strict CSP (`script-src 'self'`, `style-src 'self'`, Trusted Types required), `Referrer-Policy`, `nosniff` and a deny-all `Permissions-Policy`. Under `/api`: `nosniff`, `frame-ancestors 'none'`, `Cross-Origin-Resource-Policy: same-site`, and `Cache-Control: no-store` unless the route sets its own (the proxies). The exact values are in `SecurityHeaders.cs`.
- An HTTPS request gets `Strict-Transport-Security` on both. Behind a proxy, HTTPS is what the trusted proxy's `X-Forwarded-Proto` says: `OnStarting` reads the scheme after `UseForwardedHeadersSupport` has set it.
- Logout answers `Clear-Site-Data: "cache"` and expires the session cookies, so the cached proxies leave with the session (`SessionResponseMapper.ClearSession`). So does a refresh that refuses the refresh cookie; one refused without the cookie clears nothing.
- There is no `Development` relaxation.
- React Aria injects an inline `<style>` unless an element with id `react-aria-pressable-style` exists. `index.html` carries an empty `<template>` with that id, and `src/app/base.css` ships the rule. The E2E CSP check catches a rename.
- A feature that needs a browser permission adds it to `Permissions-Policy` in its own change.

## Tests

- **Seam 1** (`UiServingTests`, `SecurityHeadersTests`): the in-process host on a fixture web root.
- **Seam 2** (`update-notice.test.tsx`): the notice, with `renderApp`'s fake `updates` in place of the registration. `SettingsPage.test.tsx` covers the install hint on each platform, dispatching `beforeinstallprompt` itself.
- **Seam 3** (`app-shell.test.ts`, `register-service-worker.test.ts`): the service worker's routes and take-over on an in-memory cache, and its registration and update check.
- **Seam 4** (`src/Anichron.UI/e2e/`): Playwright against the built image (`src/docker-compose.e2e.yml`, Caddy on HTTPS because the cookies are `Secure`). It checks headers, caching, the compressed copies and axe; `home-screen.spec.ts` checks the head tags, the manifest and its icons. Users are created only through the public API, and the compose file raises the rate limits and answers a refused sign-in without its delay.
- Every spec takes `test` from `e2e/test.ts` (an ESLint guard says so), whose automatic fixture fails a test on a page error, a CSP or Trusted Types violation, or a request to another origin. Screenshots go through its `capture`, which ignores only the source-less inline style WebKit's screenshot injects.
- `forget.spec.ts` copies its own photos into `run/forget-<project>` (`forgetUser`), deletes one and asks for a crawl, so no other spec's library loses a file.
- **Locally,** `scripts/verify.sh e2e` runs them on a stack of its own, built from the checkout and gone afterwards (`E2EStack`, `src/Anichron.Tools/Verification/`); a failed run leaves its logs at the path it prints. The hook `scripts/verify-guard.sh` sends a direct start of the stack there.
- **The stack's logs are judged too,** in CI and locally: an error of the API, the Worker or the migration fails the run (`scripts/stack-errors.sh`). One that a test causes by what it does gets an entry in `scripts/stack-errors.json`.
- Beyond the shell, the specs check the story (Seen, a burst's frames), that another user and the admin get `404` for a user's media, and the work items screen's live updates through Caddy. Screenshot tests write `capture-*.png`, which CI uploads.
- **The floor run** (ADR 0027): the `chrome-floor` project runs every spec on the Chrome for Testing build at `E2E_FLOOR_CHROME`, which CI installs at the version `pnpm floor-chrome` prints. It fails on any uncaught page error (`e2e/test.ts`), and `floor.spec.ts` checks the version. Without the variable the project is left out; in CI the config throws unless `E2E_ENGINE` names another engine.
- **One CI job per browser engine**, each on its own stack: `E2E_ENGINE` selects every project on that engine (`playwright.config.ts`).
- A job runs the spec files in parallel, so a test that changes state signs in as its own user (`createAccount`, `e2e/accounts.ts`); `admin` changes only the users a test created, and a schedule's interval, one kind per project (`work-items.spec.ts`). `mediaUser` is shared, so its assertions hold whatever the others wrote (its days' seen state).
- The E2E stack's one-shot `anichron-migrate` migrates and creates the bootstrap admin before the API starts. `up --wait` accepts its exit `0`, as it does `anichron-next-build`'s.
- The stack runs one Worker for all users, which ingests the made-up library in `e2e/media/` (its README says how it was made), or `E2E_LIBRARY`, and the copies in `e2e/media/run/`, all mounted read-only at the same path in the API and the Worker.
- Global setup signs in as the bootstrap admin with the temporary password `anichron-migrate` logged (`scripts/migrate-passphrase.sh`), so Playwright's machine needs `docker`. It creates the media user (`mediaUser`, `e2e/accounts.ts`) and its storage config.
- For each selected project, global setup then copies `e2e/media/mira/` into `run/<project>` and adds a user and config there (`hideUser`), so `hide.spec.ts` hides on a library no other project reads. It waits for every config's crawl and a later burst detection (`e2e/ingestion.ts`). `story.spec.ts` pins the browser's day with `page.clock`.
- The README's screenshots run on the same stack under their own config, `playwright.readme.config.ts` (`scripts/readme-screenshots.sh`), whose library has no burst.
- `offline.spec.ts` checks an offline reload and `update.spec.ts` the update notice, in Chromium only. Playwright cannot route an update's script request, so Caddy serves a next build's `sw.js` to a context with the `anichron-e2e-build=next` cookie (`docker-compose.e2e.yml`). Chromium fetches no service worker over a certificate it does not trust, so its project ignores certificate errors (`playwright.config.ts`).
