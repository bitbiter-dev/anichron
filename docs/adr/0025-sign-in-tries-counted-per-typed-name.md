# Sign-in tries are counted per typed name

Status: accepted (decided and designed on #900; counting before the check, change-password, the hashing bound and the /64 partition on #1186)

## Decision

- **Sign-in tries are counted per typed name,** username or email, normalised as sign-in matches it, whether or not an account has that name. A username and its account's email are counted apart.
- **A try is counted before its passphrase is checked.** The count after the try decides: a try past the allowed ones is refused unchecked, so tries arriving at once each get their own count and no more than the allowed ones are checked per cycle.
- **The last few allowed wrong tries say how many are left; the last one starts a cooldown,** during which every try with that name, the right passphrase included, answers with the time to wait. Tries in a cooldown count on without extending it. The numbers are `SignInTries` and `SignInPolicy`.
- **A count starts again** after an idle window with no try, after its cooldown, on a successful sign-in, on a right current password at a password change, and on an admin's or the operator's password reset. A disabled account's right passphrase stays counted.
- **A password change counts toward the username's count.** A wrong current password warns with `triesLeft` as sign-in does, and its cooldown is the one signing in with the username waits out.
- **A refresh never checks the count,** so sessions already signed in keep working.
- **The count lives in `SignInFailures`,** keyed by the SHA-256 of the normalised name, written only by the API through `ISignInFailures`: one upsert per try, which also deletes expired rows.
- **The answers:** a wrong sign-in stays `401 invalid_credentials` and a wrong current password `400 invalid_credentials` on `currentPassword`, each with `triesLeft` once few are left; the cooldown is `429 sign_in_cooldown` with `Retry-After`.
- **Password hashes are bounded process-wide.** `IPasswordHasher.ReserveAsync` takes a permit from one limiter with a bounded queue (`AppDefaults.Argon2`); past the queue it answers `503 service_unavailable` with `Retry-After`. Sign-in and the password change reserve before counting, so a busy answer spends no try.
- **Rate limits partition an IPv6 client by its /64,** and an IPv4-mapped address by its IPv4 address (`RateLimiting.PartitionKey`).

## Why

- **The same answers for every name:** a count only for real accounts, or a lock checked only after the passphrase, tells a guesser which accounts exist.
- **Counted before checked:** a count read before the check and written after it lets every try already in flight through.
- **A stranger cannot stall a user's devices:** a lock on the account also refused its refreshes.
- **A warning before the wait:** the user sees it coming instead of a refusal of the right passphrase, on either route.
- **A stolen access token cannot guess the password freely:** an uncounted password change would let it, and a right guess outlives the token.
- **One table and one write path:** a real and an unknown name take the same query and timing. A hashed key has a fixed length whatever is typed, and never stores a mistyped passphrase in clear.
- **The count is data in the answer:** changing the numbers needs no new error code or client.
- **Each hash takes `AppDefaults.Argon2.MemoryKiB`:** unbounded, concurrent sign-ins of any names exhaust the API's memory.
- **One host owns a /64:** keyed on the whole address, a single host has unlimited buckets.

## Rejected

- **A per-account lock with a growing wait:** showed only to the right passphrase, revealed real names, and stalled the account's sessions.
- **Counts in the API's memory:** unknown names need an eviction cap, which a flood of names uses to reset a target's count; a restart clears every cooldown, and two replicas count apart.
- **The account columns for real names plus a store for unknown ones:** two write paths with different timing, and a username and its email would share a count.
- **An error code per count left:** the policy's numbers would become the contract.
- **Expired rows deleted by a Worker kind:** spans both hosts and adds a schedule for rows that expire in minutes.
- **A database lock on the name held across the check:** each waiting try holds a pooled connection for a hash's length, so a flood on one name drains the pool for everyone.
- **A separate count per user for the password change:** a schema change and a second write path.
- **Ending the user's sessions at the change's limit:** still needs a count, and the access token outlives it.
- **The permit taken inside the hash:** sign-in counts before it hashes, so a busy answer would spend a try, and a flood of random names would push a real user into a cooldown.
- **A concurrency policy on the routes:** holds its permit through the failure floor's pad and the token's issue, misses hashes off those routes, and answers `429` rather than `503`.
- **A semaphore with no queue:** two people signing in at once could be refused.
- **A configurable IPv6 prefix:** a setting nobody has asked for.

## Consequences

- Anyone can keep a known name in a cooldown, one cooldown at a time; the sign-in rate limit per address still bounds the requests.
- A right passphrase is counted until its success clears it.
- A refused sign-in carries `SignInProblemDetails`, and a refused current password `SignInValidationProblemDetails`, in the OpenAPI document.
- A household's devices share one IPv6 bucket, as behind IPv4 NAT.
- `scripts/testbed.sh unlock` empties the table, since finding one name's row would copy the key rule into SQL.
