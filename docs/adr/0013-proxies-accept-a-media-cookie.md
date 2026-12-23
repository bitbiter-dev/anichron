# Proxies accept a media cookie

Status: accepted (decided on #347)

## Decision

`GET /api/v1/proxies/{assetId}/{type}` is the one route that also authenticates with a cookie, so `<img>` and `<video>` can load proxies. Every other route accepts only the bearer header.

- **The cookie:** `__Secure-media_token` carries the access token and expires with it.
  - Attributes: `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/api/v1/proxies`. The prefix is `__Secure-`, because `__Host-` requires `Path=/`.
  - Set by login and by a cookie refresh; never by `/login/mobile` or a body refresh. Logout clears it.
- **The scheme:** a second JWT scheme with the same validation, the security stamp's included (ADR 0031), named only by the proxy route's policy. One class owns the scheme, the policy and the route, and keeps the scheme name private.
- **Must change password** is an authorization requirement, so the cookie cannot bypass it.

## Why

- `<img>` and `<video>` cannot send a header.
- A cookie keeps the browser's own loading: video streaming, range requests and `immutable` caching.

## Rejected

- **Signed URLs:** a credential in the URL lands in logs and shared links, cannot be revoked, and changes per listing, which defeats `immutable` caching.
- **Blob fetches with the header:** JavaScript per image, no native video streaming or range requests, and every image held in memory.

## Consequences

- No write route accepts the cookie, so CSRF cannot reach a write.
- Hard to reverse once screens use `<img src>`.
- Media returns `401` after a sleep past the token's expiry, until the UI refreshes. The UI refreshes ahead of expiry and on becoming visible.
- Media also returns `401` after an account change renews the security stamp (ADR 0031): until the UI refreshes, or until the user signs in again where the change revoked the refresh tokens too.
- A new route that wants the cookie is a decision to revisit here, not a policy to reuse.
