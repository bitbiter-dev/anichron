# Sign-in tries are counted per typed name

Status: accepted (decided and designed on #900)

## Decision

- **Wrong sign-in tries are counted per typed name,** username or email, normalised as sign-in matches it, whether or not an account has that name. A username and its account's email are counted apart.
- **The last few allowed wrong tries say how many are left; the last one starts a cooldown,** during which every sign-in with that name, the right passphrase included, answers with the time to wait. The numbers are `SignInTries` and `SignInPolicy`.
- **A count starts again** after an idle window with no wrong try, after its cooldown, on a successful sign-in, and on an admin's or the operator's password reset.
- **Only signing in is affected.** A refresh never checks the count, so sessions already signed in keep working.
- **The count lives in `SignInFailures`,** keyed by the SHA-256 of the normalised name, written only by the API through `ISignInFailures`: one upsert per wrong try, which also deletes expired rows.
- **The answers:** a wrong try stays `401 invalid_credentials`, with `triesLeft` once few are left; the cooldown is `429 sign_in_cooldown` with `Retry-After`.

## Why

- **The same answers for every name:** a count only for real accounts, or a lock checked only after the passphrase, tells a guesser which accounts exist.
- **A stranger cannot stall a user's devices:** a lock on the account also refused its refreshes.
- **A warning before the wait:** the user sees it coming instead of a refusal of the right passphrase.
- **One table and one write path:** a real and an unknown name take the same query and timing. A hashed key has a fixed length whatever is typed, and never stores a mistyped passphrase in clear.
- **The count is data in the answer:** changing the numbers needs no new error code or client.

## Rejected

- **A per-account lock with a growing wait:** showed only to the right passphrase, revealed real names, and stalled the account's sessions.
- **Counts in the API's memory:** unknown names need an eviction cap, which a flood of names uses to reset a target's count; a restart clears every cooldown, and two replicas count apart.
- **The account columns for real names plus a store for unknown ones:** two write paths with different timing, and a username and its email would share a count.
- **An error code per count left:** the policy's numbers would become the contract.
- **Expired rows deleted by a Worker kind:** spans both hosts and adds a schedule for rows that expire in minutes.

## Consequences

- Anyone can keep a known name in a cooldown, one cooldown at a time; the sign-in rate limit per address still bounds the requests.
- A refused sign-in carries `SignInProblemDetails` in the OpenAPI document.
- `scripts/testbed.sh unlock` empties the table, since finding one name's row would copy the key rule into SQL.
