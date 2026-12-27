# The admin is trusted, and the admin role reads no media

Status: accepted (decided on #1184)

## Decision

- **Admins are trusted with account recovery and storage mapping, and so can reach any library:** by resetting an account's password, creating an account, or reassigning a storage root.
- **The admin role itself shows no media.** No admin screen or endpoint returns a picture, a proxy, or a memory's metadata (dates, places, faces).
- **It shows operational data:** counts, storage roots, proxy paths, hashes, sizes and errors. A file's path under a storage root appears only in an error the admin must act on.
- **Make someone an admin only if you'd trust them with the NAS.**

## Why

- The host operator can always read the disk, and on a home NAS the admin is usually the operator.

## Rejected

- **A hard boundary between the admin and a user's library.** It needs no temporary password ever shown to an admin, on creation as well as on reset, and no in-app reassignment of a root that ever had an owner. It still protects nothing from the operator.

## Consequences

- An admin reaching a library through the powers above is by design, not a vulnerability; an admin screen or endpoint that returns media is one.
- A new admin screen or endpoint returns only operational data; a count goes through `CountedForAdmin` (`docs/architecture/media-reads.md`).
- Rules refuse a media read, new ones by default.
  - In the API: `admin-reads-no-media` holds every type in `Endpoints/Admin/` and what it uses, `admin-routes-live-in-admin` keeps every type that calls `RequireAdmin` there, and `RouteTableTests` requires the admin policy of every route under `/api/v1/admin/`.
  - An admin screen in the UI gets only `AdminClient` (`src/api/admin/`) through `useAdminContext`, and an admin route's loader only that as its `api` (the `admin` route in `router.tsx`); ESLint refuses it the router context, and `admin-calls-no-media` and `admin-shows-no-media` its imports.
  - An admin data call gets only the admin paths (`AdminPaths`); ESLint refuses it any other client (only `src/api/client.ts` builds one), and `admin-api-stays-admin` another area's calls.
  - A shared hook that reads the router context is refused by ESLint unless `lint/context-readers.json` names it, and one named under `media` is refused to an admin screen.
- What an operational field gives away stays a review question: the Definition of Done's `admin-no-media`, triggered by the `Admin` folders.
