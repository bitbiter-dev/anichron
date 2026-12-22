# An access token is accepted only while its user's stamp is current

Status: accepted (designed on #1185; sign-out's reach decided there)

## Decision

- **Every user has a security stamp,** `Users.SecurityStamp`, and every access token carries the stamp it was issued with (`JwtFactory`).
- **Both JWT schemes check it on every request:** `AddJwtValidation` fails a validated token whose user is gone, whose stamp claim is missing, or whose stamp is not the row's (`AccessTokenCheck`). The failure is the usual `401`; a database outage during the check is `503`.
- **Every account change renews the stamp** in the save that makes it: a disable or enable, a promotion or demotion, a password reset (`ADMIN_RESET` included), a password change, and a sign-out. A deleted user has no row.
- **A sign-out refuses every access token the user holds,** on every device. Their refresh tokens stay valid, so the UI's refresh-and-retry renews them.
- **Claims stay true while a token is accepted:** `is_admin` and `must_change_password` cannot change without a renewal.
- **The stamp is a concurrency token,** so a renewal never overwrites another. A password change that loses answers `401`; the admin change, the reset and the sign-out reload and reapply once.
- **The admin work-item stream** checks the stamp every turn and ends when its token expires (`WorkItemEvents`).

## Why

- Without a per-request check, a token's claims hold until it expires: a disabled account keeps renewing itself through a password change, and a demoted admin keeps admin.
- One stamp covers every change with one primary-key read per request, and needs no list of issued tokens.

## Rejected

- **Rebuilding the claims from the row per request, plus a cut-off instant:** two mechanisms, and a token's `iat` is in whole seconds, so a token issued in the second of a change survives it.
- **A denylist of token ids:** none is stored, and refusing every older token still needs a per-user cut-off.
- **Shorter-lived tokens:** still accepted after the change, more refreshes against the refresh rate limit, and the stream still needs its own check.
- **A cache of stamps:** delays every revocation by its lifetime and needs invalidating across instances.

## Consequences

- Every authenticated request reads the user's row, the proxy route's included.
- After any account change, the user's other devices refresh once.
- Any tracked save of a `User` row loses to a renewal since its load; a settings change reapplies once, like the admin change.
