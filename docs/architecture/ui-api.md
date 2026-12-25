# UI API module

How the UI (`src/Anichron.UI`) calls the API.

## Where calls live

- `src/api/client.ts`: `createApiClient(tabs)` composes the router context's `api`, the session plus one module per area. Only `src/api/` touches the network (ESLint).
- `src/api/session.ts`: every call that issues, renews or ends a session (`restore`, `login`, `logout`, `changePassword`), the timer, visibility and tab handling, and the signed-in state.
- `src/api/<area>.ts`: data calls, one module per area, created by its first caller. A data call is never a session method. A query two features share keeps its key and options there too (`storageConfigsQuery`, `usersQuery`).
- `src/api/admin/`: the admin areas, composed by `client.ts` there into `AdminClient`, the `api.admin` member. An admin screen reaches it only through `useAdminContext` (`features/admin/use-admin-context.ts`), never the full client (ADR 0033).
  - Its modules take a `Client<AdminPaths>` (`admin/paths.ts`): the admin's own API paths, never `/users/me`. ESLint refuses them the full `paths`, a client of their own and `fetch`; `admin-api-stays-admin` (`.dependency-cruiser.cjs`) refuses another area's module.
- A shared hook takes its data calls as parameters. ESLint refuses it the router context unless `lint/context-readers.json` names it.

## Data calls

- An area module sends each call through `authorized`, which `createSession` hands to `client.ts`: the bearer token, and on a `401` one refresh and one retry. A token renewed meanwhile is retried without refreshing; a second `401` signs out.
- A refresh that fails without signing out throws `SessionNotRenewed`, and the query retry predicate (`src/app/query-client.ts`) stops on it.
- An area module returning memories maps each asset through the `ShowMemories` that `client.ts` hands it (`memories.ts`): it resolves proxy URLs, relative to `/api/v1/`, and picks the compact preview. It maps an `AssetDto`, a `ListedAssetDto` or a `SoftDeletedAssetDto`; shared views read only `MemoryMedia`.
- A keyset-paged list of memories is fetched through `keysetPage` (`src/api/keyset.ts`): the module keeps its own typed `client.GET` and maps each page whole. Its query is `pagedQuery` (`src/shared/paging.ts`).
- A lapsed media session is renewed once, then the failure stands (`media.renewOnce` in `src/api/media.ts`). An `<img>` or `<video>` cannot see a `401`, so its error renews and loads the source once more. One showing an object URL fails at once. See "The refresh rules".
- `src/api/media.ts` decodes a thumbnail with `new Image()` (`loadImage`), which reads the HTTP cache (proxy URLs are immutable). It settles even when refused; the `<img>` recovers as above.
- `media.downloads` is the app's one download store: one download at a time, each into an object URL. Each owner keeps and withdraws only its own ranked claim; `createDownloads` ranks them and says which are served. A `401` renews the media session and retries once, by the same rule. What arrived stays for the session, within the limits in `createDownloads`.
  - While the page is being left, the store holds back what arrives until the leave event is over (`watchLeaving`): WebKit sends an image request made then as a ping, which `connect-src` refuses for an object URL. `createAppRouter` takes the API client and only then creates the router's history, so `createMedia`'s listeners come before history's `beforeunload` listener and run first.
- The owners: `loadStory`'s first picture (`picture`), the story's and browsing's window (`wantedOf` in `features/on-this-day/prefetch.ts` and `shared/browsing.ts`), and Today's card's other thumbnails (`cardThumbnails` in `day-view.ts`), newest first, once the card and the tray's first page have shown (`use-today-card.ts`). A closing story keeps the picture it shrinks until it has shrunk (`transitions.ts`). Burst details keep nothing.
- A story opens once its first picture has arrived, or at once when the app already decoded its thumbnail (`loadStory` in `features/on-this-day/day.ts`, its memory from the cached day or the recent days).
- The story renders pictures from the store, and a loading picture's thumbnail once decoded (`standInOf`): no extra request while the HTTP cache holds it.
- What a memory shows now (its cover, its shown frames, their count) comes only from `features/on-this-day/shown-memory.ts`: a render follows the burst's cached frames (`useShown`), an event reads them once (`shownNow`).
- A picture fails only once none of it has arrived for `loadMilliseconds` (`mediaProgressed` in `story.ts`). A Live Photo video the server refuses plays from the network instead.
- The tray of recent days reads `recentDays` (`src/api/flashbacks.ts`): one request for the first page of days before today, and one for all the earlier pages shown (`features/on-this-day/use-recent-days.ts`). Closing a story reloads it.
- A story that shows its day's last memory marks the day seen (`seenMutation`, `day.ts`): the cached day and recent days show it seen at once, and `flashbacks.markSeen` keeps the date seen in every later read until the user changes, whether or not the write succeeded. A failed write says nothing.

- `softDeleted.purge` (`src/api/soft-deleted.ts`) forgets removed memories and `hidden.setHidden` (`src/api/hidden.ts`) unhides or hides several; each caller sends its ids in chunks of its limit from `api/generated/limits.ts`, one call after another (`shared/chunks.ts`). The ids a purge accepts stay out of every later page until the user changes, since the Worker deletes them later.
- `library.read` (`src/api/library.ts`) is Settings' stacks: each list's count, covers and whether it holds something new, the covers' thumbnails resolved like a memory's (`proxyUrl`, `memories.ts`). `library.visit` marks a list seen; Removed and Undated send it after their first page and show the page once it is answered (`src/shared/library-visit.ts`); a failure is ignored.

## The event stream

- `src/api/event-stream.ts` reads a Server-Sent Events response with `fetch`, so the request carries the bearer token through `authorized`. An area module imports it lazily (`admin/work-items.ts`).
- It reconnects from the last event id after a clean end, a network failure or a refusal, waiting `Retry-After` or its backoff (`createBackoff`, `src/shared/backoff.ts`, shared with the session and the start screen's retry). A `403` or `404` ends it for good.
- The caller owns the `AbortSignal`: the work queue closes its stream on unmount and while the tab is hidden (`features/admin/work-queue/stream.ts`).

## The signed-in user

- The session holds the `user` from every session response and clears it with the session.
- **`session.onUserChange` is the one signal that the user changed**, heard before `onChange`. Per-user client state clears on it, never by comparing ids itself.
- A change of user, signing out included, in this tab or from another, clears the query cache and the shell's toasts (`createAppRouter`) and the forgotten ids (`soft-deleted.ts`), and `SignedIn` remounts its views per user, so the next user never sees the previous one's data.
- Settings are read from the held user and written through `src/shared/settings.ts`: it saves first, then revises the held user, which fires only `onChange`.
- The UI's Language follows the held user's `language` on every change, renewals included (`src/shared/language.ts`); a stored tag with no translation, or no user, follows the browser.
- The glass follows a drag's preview, else the held user's `glass`, else the default (`src/shared/glass.ts`); a release saves, and a failed save drops the preview.
- `session.user()` is synchronous and stable between changes. Views read it through `src/shared/use-user.ts`: signed-in views through `useSignedInUser()`, `SignedIn` through `useUser()`.
- Signed in means a user is held. The `signed-in` route's `beforeLoad` puts it in the route context, so a guard below it reads `context.user`; the login route calls `isSignedIn()`.
- A user without photos (`hasPhotos` in `src/features/on-this-day/day.ts`) gets no flashback request: Today shows the no-photos message in place of the memories, and the day route redirects to `/`.
- A user in a forced password change (`mustChangePassword`) reaches no shell route: the `shell` route's `beforeLoad` redirects to `/change-password`, carrying the address in `redirect`. Once the flag is clear, that route redirects to `returnPath`. The API enforces the rule on its own.

## Failures

- A call the server refuses or cannot answer throws `ProblemError`, carrying the UI's `Problem` (`src/api/problem.ts`).
- A by-id read or write resolves to `null` on `404`, and on `403` where access can end, instead of throwing (`src/api/gone.ts`: `unlessGone`, `unlessMissing`, `answeredUnlessMissing`). A screen shows `NotFoundNotice` (`src/shared/ui/NotFoundNotice.tsx`) in place of a `null` user, with a link back; other callers tell the user what is gone or drop the config.
- `problemOf(error)` reads it, and anything else becomes the generic problem. A screen keys its messages by `ErrorCode`.
- A form is `useProblemForm` (`src/shared/use-problem-form.ts`): a problem naming a sent field shows on that field, any other on the form, and `Retry-After` counts down (`FormStatus`). A problem with `triesLeft` shows the form's `counted` message for its code, with the count.
- A screen whose data fails to load shows `shared/ui/Failed.tsx` with its own "failed" message, or the shared "unreachable" one (`loadFailure`, `src/shared/failure.ts`). A paged list's later page failure is `MoreFailed`, with its own "failedMore" message.
- Once a query has data, a failed refetch keeps it and shows no failure (`failedToLoad` and `loadedFailure` in `src/shared/failure.ts`; `pageStateOf` uses them too). Only a live Worker or schedule status says its read failed beside what it shows.
- A failed action (a mutation outside a form) resolves like a form: the screen's own map, the shared one, then its fallback (`actionFailure`, `src/shared/messages.ts`). A batch that partially succeeded uses a count message for the failed remainder; the item count matters more than the error code there.

## The refresh rules

The single-flight refresh, its schedule, the `401` handling and the tab messages are in `session.ts` and written once. CLAUDE.md, "Session" and "Tabs", states them.

- The refresh token travels in the `__Host-refresh_token` cookie (`AuthEndpoints`), `HttpOnly`, `Secure` and `SameSite=Strict`. Its path stays `/`: the prefix requires it, and the password change reads the cookie too.
- A media error refreshes when the media cookie may have lapsed, and once per access token otherwise (`renewMedia()`): an account change elsewhere refuses the cookie early (ADR 0031). A media error has no status, and refresh is rate-limited, so the token a media refresh issues grants no other.
- A device clock fast enough to lose the cookie before `renewAt` keeps its media broken until the scheduled refresh.
