# The admin is trusted, and the admin role reads no media

Status: accepted (decided on #1184)

## Decision

- **Admins are trusted with account recovery and storage mapping, and so can reach any library:** by resetting an account's password, creating an account, or reassigning a storage root.
- **The admin role itself shows no media.** No admin screen or endpoint returns a picture, a proxy, or a memory's metadata (dates, places, faces).
- **It shows operational data:** counts, storage roots, proxy paths, hashes, sizes and errors. A file's path under a storage root appears only in an error the admin must act on.
- **Make someone an admin only if you'd trust them with the NAS** (`docs/self-hosting.md`).

## Why

- The host operator can always read the disk, and on a home NAS the admin is usually the operator.

## Rejected

- **A hard boundary between the admin and a user's library.** It needs no temporary password ever shown to an admin, on creation as well as on reset, and no in-app reassignment of a root that ever had an owner. It still protects nothing from the operator.

## Consequences

- A temporary password, a new account and a reassigned storage root each let an admin sign in to a library; none of them is a media read of the admin role.
- A new admin screen or endpoint returns only operational data; a count goes through `CountedForAdmin` (`docs/architecture/media-reads.md`).
