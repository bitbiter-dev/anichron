# An access token is accepted only while its user's stamp is current

Status: accepted (designed on #1185; sign-out's reach decided there and on #1301; sessions under the lock on #1294)

## Decision

- **Every user has a security stamp,** `Users.SecurityStamp`, and every access token carries the stamp it was issued with (`JwtFactory`).
- **Both JWT schemes check it on every request:** `AddJwtValidation` fails a validated token whose user is gone, whose stamp claim is missing, or whose stamp, `is_admin` or `must_change_password` is not the row's (`AccessTokenCheck`, one read). The failure is the usual `401`; a database outage during the check is `503`.
- **Every account change renews the stamp** in the save that makes it: a disable or enable, a promotion or demotion, a password reset (`ADMIN_RESET` included), a password change, and a sign-out. A deleted user has no row.
- **A sign-out refuses every access token the user holds,** on every device. It ends only the session of the refresh token it presents, when that token is the caller's, by refresh's rule for a rotated one (ADR 0017); the other refresh tokens stay valid, so the UI's refresh-and-retry renews them.
- **Claims stay true while a token is accepted:** `is_admin` and `must_change_password` cannot change without a renewal, and a token whose claims differ from the row is refused.
- **Account changes queue on the user's row:** each runs through `IUserRepository.ChangeAccountAsync`, which takes `FOR NO KEY UPDATE` on it and starts from the committed row. Only it can renew a stamp; a new user's first stamp is set when it is made.
- **A session starts, rotates or ends under the same lock:** a sign-in, a refresh, a sign-out and the replayed-token response (ADR 0017) run through it, and registration and `TokenCleanup` stay outside it.
- **A sign-in checks the password hash again under the lock:** a hash that moved, or a user gone, answers as a wrong password and clears no tries. Verifying runs before the lock.
- **A password change checks the stamp again under the lock:** one that moved since the token was issued answers `401`. Hashing and the breached-password check run before the lock.
- **The admin work-item stream** runs the same check every turn and ends when its token expires (`WorkItemEvents`).

## Why

- Without a per-request check, a token's claims hold until it expires: a disabled account keeps renewing itself through a password change, and a demoted admin keeps admin.
- One stamp covers every change with one primary-key read per request, and needs no list of issued tokens.
- Comparing the claims in the same read makes a leaked signing key worth no more than the account it signs for.
- With every session write under the lock, ending every session misses none in flight. Registration needs none, since nobody else sees a new user, and an expired token is no live session.
- A sign-in compares the hash, not the stamp: a sign-out elsewhere renews the stamp and refutes no password.

## Rejected

- **Rebuilding the claims from the row per request, plus a cut-off instant:** two mechanisms, and a token's `iat` is in whole seconds, so a token issued in the second of a change survives it. Comparing the claims needs no cut-off: the stamp still dates the token.
- **A denylist of token ids:** none is stored, and refusing every older token still needs a per-user cut-off.
- **Shorter-lived tokens:** still accepted after the change, more refreshes against the refresh rate limit, and the stream still needs its own check.
- **A cache of stamps:** delays every revocation by its lifetime and needs invalidating across instances.
- **The stamp as a concurrency token:** every tracked `User` save loses to a renewal since its load, and answers `500` unless its writer retries.
- **A `409` for every lost save:** a contract change on every route that saves a user, and a harmless settings race shows an error.
- **Retrying until the save wins:** unbounded, and no architecture rule can see whether a save carries a tracked `User`.
- **A second, shared lock for session inserts:** another lock mode with its own re-read, and a refresh keeps a lost-rotation answer and its retry. It buys only parallel refreshes of one user.
- **A session stamp on `Users` and `RefreshTokens`, compared at refresh:** two columns and a second stamp with its own renewal rules, and an overlapping sign-in answers `200` with a session that is already dead.
- **Session writes handed out only inside the lock's callback:** registration and `TokenCleanup` still write outside it, so the open repository stays beside the handle, for too few writers.

## Consequences

- Every authenticated request reads the user's row, the proxy route's included.
- After any account change, the user's other devices refresh once.
- A save that renews nothing, a settings change, carries no condition and never conflicts with a renewal.
- One user's sign-ins, refreshes and account changes queue, each waiter holding a pooled connection; a user's deletion and an account change wait for each other.
- Every sign-in and refresh reads the user again under the lock, with their storage configs.
