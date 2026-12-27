# Refresh tolerates a just-rotated token

Status: accepted (decided on #345; the ended successor on #1294)

## Decision

`POST /api/v1/auth/refresh` rotates the refresh token, and treats a replayed rotated token as theft: it revokes every session the user has. One exception: presenting the token rotated last, within **30 seconds** of its rotation, revokes its successor and issues a fresh pair instead.

- The window is a constant, not a setting.
- A token revoked without a successor is only refused. Its replay revokes nothing, so the session a passphrase change issues survives the other devices' next refresh.
- A rotated token whose direct successor was ended, not rotated on, is only refused too: a refresh that lost its response just before a passphrase change presents one.
- An older token, or one whose successor is still active after the window, revokes every session.
- The successor is revoked because issued tokens are stored hashed and cannot be handed out again.
- Two simultaneous refreshes with one token queue on the user's lock (ADR 0031). The second reads the token as rotated, which the window covers.
- The web UI serialises refreshes across tabs with a Web Lock. The window covers what the lock cannot: a response that never arrived.
- **A sign-out presenting a rotated token follows the same rule** (`TokenService.RevokeAsync`): within the window it revokes only the successor, outside it every session of the user. It acts only on the caller's own token, and one a refresh would only refuse revokes nothing.

## Why

- Rotation with reuse detection is how a stolen refresh token is noticed.
- Two ordinary cases replay a just-rotated token: tabs refreshing together, and a phone that sleeps or drops its connection before the response to its refresh arrives. Without tolerance, either one revokes every session the user has.

## Rejected

- **Only the Web Lock:** a phone that loses a refresh response would revoke all of the user's sessions on its next refresh.
- **Only the window:** tabs would routinely replay the same cookie and revoke each other's tokens.
- **No reuse detection:** a stolen token would never be noticed.
- **Every revoked token as reuse:** a device signed out by a passphrase change would, on its next refresh, end the session the change issued.

## Consequences

- A stolen token replayed within 30 s of the owner's refresh is accepted once. The owner's next refresh then trips reuse detection and ends both sessions.
- The window is part of the refresh contract; removing it signs out phones that lose a response.
