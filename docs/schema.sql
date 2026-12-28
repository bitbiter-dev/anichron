CREATE TABLE "SignInFailures" (
    "NameHash" bytea NOT NULL,
    "Failures" integer NOT NULL,
    "ExpiresAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_SignInFailures" PRIMARY KEY ("NameHash")
);
COMMENT ON TABLE "SignInFailures" IS 'Sign-in tries per typed name, each counted before its check, whether or not an account has that name. Written only by the API, outside SaveChanges; a row is deleted once expired, on success and on a password reset.';
COMMENT ON COLUMN "SignInFailures"."NameHash" IS 'SHA-256 of the typed name, normalised as sign-in matches it: a fixed-length key whatever was typed, never the name in clear.';
COMMENT ON COLUMN "SignInFailures"."Failures" IS 'Tries since the count last started; at SignInTries.Allowed the name is in a cooldown, and a later try is not checked.';
COMMENT ON COLUMN "SignInFailures"."ExpiresAt" IS 'When the count starts again: the idle window after the last try, or the cooldown''s end.';


CREATE TABLE "Users" (
    "Id" uuid NOT NULL,
    "Username" text NOT NULL,
    "Email" text NOT NULL,
    "PasswordHash" text NOT NULL,
    "IsAdmin" boolean NOT NULL,
    "IsDisabled" boolean NOT NULL,
    "MustChangePassword" boolean NOT NULL,
    "SecurityStamp" uuid NOT NULL DEFAULT (gen_random_uuid()),
    "StoryOpeningEnabled" boolean NOT NULL DEFAULT TRUE,
    "StoryReactionsEnabled" boolean NOT NULL DEFAULT TRUE,
    "StoryYearChangeEnabled" boolean NOT NULL,
    "Language" character varying(30),
    "Glass_Blur" integer,
    "Glass_Opacity" numeric(3,2),
    CONSTRAINT "PK_Users" PRIMARY KEY ("Id")
);
COMMENT ON TABLE "Users" IS 'Owns storage configs and interactions. All identity writes happen in the API; the Worker only reads.';
COMMENT ON COLUMN "Users"."Username" IS 'Always stored trimmed and lowercased: an EF value converter applies IdentityNormalizer.Normalize on every write and to every equality comparison against this column, so the case-sensitive unique index cannot hold two spellings of one name.';
COMMENT ON COLUMN "Users"."Email" IS 'Always stored trimmed and lowercased: an EF value converter applies IdentityNormalizer.Normalize on every write and to every equality comparison against this column, so the case-sensitive unique index cannot hold two spellings of one name.';
COMMENT ON COLUMN "Users"."PasswordHash" IS 'Argon2id. The parameters live with the hasher, not here, so rotating them does not require a migration.';
COMMENT ON COLUMN "Users"."MustChangePassword" IS 'Set with every temporary password. Every protected route then answers 403 except the handful needed to change it.';
COMMENT ON COLUMN "Users"."SecurityStamp" IS 'An access token is accepted only while it carries this value; renewing it refuses every older token (ADR 0031). Renewed only under a lock on the row, so two renewals cannot overwrite each other.';
COMMENT ON COLUMN "Users"."StoryOpeningEnabled" IS 'Whether a story tapped on Home pops out of its thumbnail and shrinks back into it; off, it fades. The UI also fades under reduced motion.';
COMMENT ON COLUMN "Users"."StoryReactionsEnabled" IS 'Whether starring, liking and hiding a memory play their flourishes, and hide waits for its own; off, only the colour changes and hide acts at once. The UI also skips them under reduced motion.';
COMMENT ON COLUMN "Users"."StoryYearChangeEnabled" IS 'Whether the story pushes the next year group in when it moves to another year; off, it cuts. The UI also cuts under reduced motion.';
COMMENT ON COLUMN "Users"."Language" IS 'A language tag, checked only for shape. Null follows the browser. The UI owns the list of languages and treats a tag it cannot show as null.';
COMMENT ON COLUMN "Users"."Glass_Blur" IS 'The backdrop blur of the UI''s glass, in px. Null in both Glass columns follows the UI''s default.';
COMMENT ON COLUMN "Users"."Glass_Opacity" IS 'The opacity of the UI''s glass surfaces. Null in both Glass columns follows the UI''s default.';


CREATE TABLE "WorkScheduleIntervals" (
    "Kind" text NOT NULL,
    "IntervalHours" integer NOT NULL,
    CONSTRAINT "PK_WorkScheduleIntervals" PRIMARY KEY ("Kind"),
    CONSTRAINT "CK_WorkScheduleIntervals_IntervalHours" CHECK ("IntervalHours" BETWEEN 1 AND 743)
);
COMMENT ON TABLE "WorkScheduleIntervals" IS 'How often each periodic kind runs, one row per kind for every storage config alike. The migrate command inserts a missing row with the kind''s default and keeps a stored one; only the API changes an interval, and every Worker reads them at each scheduler tick.';
COMMENT ON COLUMN "WorkScheduleIntervals"."Kind" IS 'WorkKind, persisted as text, as in WorkItems.Kind.';
COMMENT ON COLUMN "WorkScheduleIntervals"."IntervalHours" IS 'Whole hours from a schedule''s last finish until it is due again. No schedule can be switched off.';


CREATE TABLE "Invites" (
    "Id" uuid NOT NULL,
    "TokenHash" character varying(44) NOT NULL,
    "CreatedAt" timestamp with time zone NOT NULL,
    "ExpiresAt" timestamp with time zone NOT NULL,
    "UsedAt" timestamp with time zone,
    "CreatedByUserId" uuid,
    "UsedByUserId" uuid,
    CONSTRAINT "PK_Invites" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_Invites_Users_CreatedByUserId" FOREIGN KEY ("CreatedByUserId") REFERENCES "Users" ("Id") ON DELETE SET NULL,
    CONSTRAINT "FK_Invites_Users_UsedByUserId" FOREIGN KEY ("UsedByUserId") REFERENCES "Users" ("Id") ON DELETE SET NULL
);
COMMENT ON TABLE "Invites" IS 'Admin-issued registration tokens. Registration requires one; the first user (bootstrap admin) is exempt. Redemption is a read-then-write race, which is why this is the only table carrying a concurrency token.';
COMMENT ON COLUMN "Invites"."TokenHash" IS 'Hash, never the token itself. 44 chars — base64 of a 32-byte value.';


CREATE TABLE "LibraryVisits" (
    "UserId" uuid NOT NULL,
    "List" text NOT NULL,
    "VisitedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_LibraryVisits" PRIMARY KEY ("UserId", "List"),
    CONSTRAINT "FK_LibraryVisits_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "LibraryVisits" IS 'When the user last opened a list of their library. Settings badges the list when a row arrived after it (MediaAssets.ArrivedAt). Written by the API; deleted with the user.';
COMMENT ON COLUMN "LibraryVisits"."UserId" IS 'The user who opened the list; a visit is never shared between users.';
COMMENT ON COLUMN "LibraryVisits"."List" IS 'The list opened, a LibraryList name.';
COMMENT ON COLUMN "LibraryVisits"."VisitedAt" IS 'When the user last opened the list; each opening moves it to the server''s now.';


CREATE TABLE "RefreshTokens" (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "TokenHash" text NOT NULL,
    "CreatedAt" timestamp with time zone NOT NULL,
    "ExpiresAt" timestamp with time zone NOT NULL,
    "RevokedAt" timestamp with time zone,
    "ReplacedById" uuid,
    CONSTRAINT "PK_RefreshTokens" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_RefreshTokens_RefreshTokens_ReplacedById" FOREIGN KEY ("ReplacedById") REFERENCES "RefreshTokens" ("Id") ON DELETE SET NULL,
    CONSTRAINT "FK_RefreshTokens_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "RefreshTokens" IS 'Issued and revoked by the API; expired rows are swept by the Worker''s TokenCleanup work item. One of the few tables both services touch.';
COMMENT ON COLUMN "RefreshTokens"."TokenHash" IS 'Hash, never the token itself — a database disclosure must not hand out usable sessions.';
COMMENT ON COLUMN "RefreshTokens"."ReplacedById" IS 'The token this one was rotated into. Presenting this token shortly after RevokedAt, while that one is still active, is a lost refresh response, not theft: the successor is rotated in its place (ADR 0017 sets the window).';


CREATE TABLE "SeenDays" (
    "UserId" uuid NOT NULL,
    "Date" date NOT NULL,
    "SeenAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_SeenDays" PRIMARY KEY ("UserId", "Date"),
    CONSTRAINT "FK_SeenDays_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "SeenDays" IS 'A calendar date whose On This Day the user played as a story up to its last memory. Written by the API when the story reaches that memory, never unset or pruned; deleted with the user.';
COMMENT ON COLUMN "SeenDays"."UserId" IS 'The user who saw the day; seen is never shared between users.';
COMMENT ON COLUMN "SeenDays"."Date" IS 'The day seen, the year included: the same day and month next year starts unseen.';
COMMENT ON COLUMN "SeenDays"."SeenAt" IS 'When the story first reached the day''s last memory; a later watch keeps it.';


CREATE TABLE "StorageConfigs" (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "RootPath" text NOT NULL,
    "IsDisabled" boolean NOT NULL,
    "IsRemoving" boolean NOT NULL,
    CONSTRAINT "PK_StorageConfigs" PRIMARY KEY ("Id"),
    CONSTRAINT "CK_StorageConfigs_RemovingIsDisabled" CHECK (NOT "IsRemoving" OR "IsDisabled"),
    CONSTRAINT "FK_StorageConfigs_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "StorageConfigs" IS 'A storage root assigned to one user. This is the boundary that scopes assets to a user and lets several Workers each monitor a separate config.';
COMMENT ON COLUMN "StorageConfigs"."RootPath" IS 'GLOBALLY unique, not per user: a path cannot be assigned to two configs across all users. Two users indexing the same directory would duplicate every asset and let one user''s config removal cascade away the other''s rows.';
COMMENT ON COLUMN "StorageConfigs"."IsDisabled" IS 'Switched off by an admin: its assets show to no one, it is not crawled and no work is queued for it, but every row is kept until it is enabled again.';
COMMENT ON COLUMN "StorageConfigs"."IsRemoving" IS 'An admin removed it while its work was running. The row is deleted, cascading, once no item of it runs.';


CREATE TABLE "WorkerPresences" (
    "Name" text NOT NULL,
    "UserId" uuid,
    "LastSeenAt" timestamp with time zone NOT NULL,
    "ExpiresAt" timestamp with time zone NOT NULL,
    "AbandonedKind" text,
    "AbandonedOwnerName" text,
    "ShortOfSpaceFreeBytes" bigint,
    CONSTRAINT "PK_WorkerPresences" PRIMARY KEY ("Name"),
    CONSTRAINT "FK_WorkerPresences_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "WorkerPresences" IS 'A Worker and the users it serves, refreshed on every poll. Written only by the Worker; the API reads it. WorkItemRetention deletes a row expired for longer than the retention.';
COMMENT ON COLUMN "WorkerPresences"."Name" IS 'The Worker''s claimant name, as in WorkItems.ClaimedBy: its user, or * for every user, at its host.';
COMMENT ON COLUMN "WorkerPresences"."UserId" IS 'The user whose storage configs the Worker serves; null for every user''s. Deleting the user deletes the row: the Worker''s beats then fail, it still claims unscoped items until it stops, and it refuses to start again.';
COMMENT ON COLUMN "WorkerPresences"."LastSeenAt" IS 'The Worker''s last beat, or its graceful stop.';
COMMENT ON COLUMN "WorkerPresences"."ExpiresAt" IS 'The Worker counts as running until then: a lease past its last beat, or its graceful stop.';
COMMENT ON COLUMN "WorkerPresences"."AbandonedKind" IS 'WorkKind, as text, of the item the Worker stopped for at LastSeenAt because the item did not stop within the cancel grace; null otherwise. A snapshot, so it outlives the item. The next beat clears it.';
COMMENT ON COLUMN "WorkerPresences"."AbandonedOwnerName" IS 'The username owning that item''s storage config, a snapshot taken at the stop; null for an unscoped item or none. The next beat clears it.';
COMMENT ON COLUMN "WorkerPresences"."ShortOfSpaceFreeBytes" IS 'The proxy disk''s free bytes at the last beat, while no more than this Worker''s reserve was free; null while there is enough, or when the measurement failed. Only the Worker knows its reserve, so it applies the rule and the API reads the outcome. Read only while the Worker runs.';


CREATE TABLE "IngestionFailures" (
    "StorageConfigId" uuid NOT NULL,
    "FilePath" text NOT NULL,
    "Fingerprint" text NOT NULL,
    "Failures" integer NOT NULL,
    "Reason" character varying(500) NOT NULL,
    "FirstFailedAt" timestamp with time zone NOT NULL,
    "LastFailedAt" timestamp with time zone NOT NULL,
    "RetryAfter" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_IngestionFailures" PRIMARY KEY ("StorageConfigId", "FilePath"),
    CONSTRAINT "FK_IngestionFailures_StorageConfigs_StorageConfigId" FOREIGN KEY ("StorageConfigId") REFERENCES "StorageConfigs" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "IngestionFailures" IS 'A file of a storage config whose ingestion failed on its last attempted crawl. Written only by the Worker''s crawl, once per crawl: a success or a complete walk that no longer finds the file deletes the row. The API never reads it, since its paths are media data.';
COMMENT ON COLUMN "IngestionFailures"."FilePath" IS 'The item''s primary path relative to the storage config root, as MediaAssets.FilePath: a Live Photo''s photo.';
COMMENT ON COLUMN "IngestionFailures"."Fingerprint" IS 'Length and last-write time of each of the item''s files, taken before the failed attempt read them. A crawl that sees another fingerprint tries the file at once.';
COMMENT ON COLUMN "IngestionFailures"."Failures" IS 'Consecutive crawls whose attempt failed on this fingerprint; a changed fingerprint starts again at 1.';
COMMENT ON COLUMN "IngestionFailures"."Reason" IS 'The last failure''s exception type and message, truncated.';
COMMENT ON COLUMN "IngestionFailures"."RetryAfter" IS 'A crawl before this time skips the file while its fingerprint holds. The delay doubles with each failure, up to Worker:IngestionRetryMaxDays.';


CREATE TABLE "WorkItems" (
    "Id" uuid NOT NULL,
    "Kind" text NOT NULL,
    "Payload" jsonb NOT NULL,
    "DedupKey" text,
    "StorageConfigId" uuid,
    "RequestedBy" uuid,
    "RequestedAt" timestamp with time zone NOT NULL,
    "Status" text NOT NULL,
    "Attempt" integer NOT NULL,
    "Stalls" integer NOT NULL,
    "ClaimedBy" text,
    "StartedAt" timestamp with time zone,
    "LeaseUntil" timestamp with time zone,
    "FinishedAt" timestamp with time zone,
    "UpdatedAt" timestamp with time zone NOT NULL,
    "CancelRequestedAt" timestamp with time zone,
    "ProgressDone" bigint NOT NULL,
    "ProgressTotal" bigint,
    "Result" jsonb,
    "Error" text,
    CONSTRAINT "PK_WorkItems" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_WorkItems_StorageConfigs_StorageConfigId" FOREIGN KEY ("StorageConfigId") REFERENCES "StorageConfigs" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_WorkItems_Users_RequestedBy" FOREIGN KEY ("RequestedBy") REFERENCES "Users" ("Id") ON DELETE SET NULL
);
COMMENT ON TABLE "WorkItems" IS 'Durable work for the Worker, scheduled by Workers or requested by an admin. Only IWorkQueue inserts rows; the API''s only other writes are an admin''s cancel and a storage config''s stop, and every other state change belongs to the Worker''s executor. Delivery is at least once, so handlers start from scratch and converge.';
COMMENT ON COLUMN "WorkItems"."Kind" IS 'WorkKind, persisted as text. Picks the payload type and the handler through the registry, never through a switch.';
COMMENT ON COLUMN "WorkItems"."Payload" IS 'The kind''s IWorkPayload, serialised with System.Text.Json and NodaTime settings.';
COMMENT ON COLUMN "WorkItems"."DedupKey" IS 'Opt-in coalescing. While an item with this key is Queued, enqueueing the same key returns that item instead of adding a second; the partial unique index enforces it.';
COMMENT ON COLUMN "WorkItems"."StorageConfigId" IS 'The storage config the work belongs to, or null for unscoped work. A per-user Worker claims only its user''s configs and unscoped work; deleting the config deletes its items. At most one item per config is Running, across all Workers, so two attempts never touch one config''s files at once: the claim passes over a busy config, and a partial unique index rejects a racing second claim.';
COMMENT ON COLUMN "WorkItems"."RequestedBy" IS 'The user who asked for the work: an admin, or the owner of the assets a purge forgets; null when a Worker''s scheduler enqueued it.';
COMMENT ON COLUMN "WorkItems"."Status" IS 'Queued, Running, Succeeded, Failed or Cancelled, persisted as text.';
COMMENT ON COLUMN "WorkItems"."Attempt" IS 'Incremented by every claim. Every write a Worker makes while running an item is fenced by (Id, Attempt), so an attempt that lost its lease changes nothing.';
COMMENT ON COLUMN "WorkItems"."Stalls" IS 'Lease expiries, counted by lease recovery. A graceful shutdown hands the item back without counting one; the item fails as stalled once the limit is reached.';
COMMENT ON COLUMN "WorkItems"."ClaimedBy" IS 'The claiming Worker''s name from WorkerName.Of: its user, or * for every user, at its host. Matches WorkerPresences.Name, which names the Worker''s current item.';
COMMENT ON COLUMN "WorkItems"."LeaseUntil" IS 'Extended by every heartbeat. A Running item past it belongs to a dead or paused Worker and goes back to the queue.';
COMMENT ON COLUMN "WorkItems"."UpdatedAt" IS 'Moves on every insert, claim and transition, and on a heartbeat only when the progress snapshot changed, so a reader can ask what changed since a point in time.';
COMMENT ON COLUMN "WorkItems"."CancelRequestedAt" IS 'When an admin asked to cancel the item. A Queued item is cancelled at once; a Running one keeps running until the Worker''s next heartbeat reads this and cancels its handler. A requested item is never queued again: release and lease recovery end it Cancelled. A cancelled periodic item counts as that run, so the next one follows a full interval later.';
COMMENT ON COLUMN "WorkItems"."ProgressTotal" IS 'With ProgressDone, the latest progress snapshot (done, optional total), overwritten by each heartbeat; no history is kept.';
COMMENT ON COLUMN "WorkItems"."Result" IS 'The handler''s results summary, written when the item succeeds, or when it is cancelled after its handler returned one; a Cancelled item''s results are partial.';


CREATE TABLE "ProxyOrphans" (
    "Id" uuid NOT NULL,
    "SweepId" uuid NOT NULL,
    "ProxyPath" text NOT NULL,
    "StorageConfigId" uuid,
    "SizeBytes" bigint NOT NULL,
    "LastWriteTime" timestamp with time zone NOT NULL,
    "DeletionOutcome" text,
    "ProcessedAt" timestamp with time zone,
    CONSTRAINT "PK_ProxyOrphans" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_ProxyOrphans_WorkItems_SweepId" FOREIGN KEY ("SweepId") REFERENCES "WorkItems" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "ProxyOrphans" IS 'A file under the proxy root that a ProxySweep found unreferenced by any ProxyFiles row, soft-deleted assets'' included, and last written more than an hour before the scan. Written only by the Worker; the API reads it. Nothing is deleted until an admin asks, and a ProxyDeletion re-checks each file before it removes it.';
COMMENT ON COLUMN "ProxyOrphans"."SweepId" IS 'The ProxySweep work item that found the file; retention of the item purges its report.';
COMMENT ON COLUMN "ProxyOrphans"."ProxyPath" IS 'Path relative to the proxy root, compared as is with ProxyFiles.ProxyPath.';
COMMENT ON COLUMN "ProxyOrphans"."StorageConfigId" IS 'The storage config named by the file''s directory, read through IProxyDirectoryStrategy; null when the path names none. No foreign key: the config may be gone already, or go later.';
COMMENT ON COLUMN "ProxyOrphans"."SizeBytes" IS 'Size at the scan. A deletion skips the file when its size has changed since.';
COMMENT ON COLUMN "ProxyOrphans"."LastWriteTime" IS 'Last write time at the scan, truncated to microseconds. A deletion skips the file when it has changed since.';
COMMENT ON COLUMN "ProxyOrphans"."DeletionOutcome" IS 'Deleted, SkippedReferenced, SkippedChanged, Missing or Failed, persisted as text; null until a deletion processed the file. A processed orphan is never processed again.';


CREATE TABLE "BurstChecks" (
    "AssetId" uuid NOT NULL,
    "CheckedAt" timestamp with time zone NOT NULL,
    "IsCandidate" boolean NOT NULL,
    "CameraBurstId" text,
    CONSTRAINT "PK_BurstChecks" PRIMARY KEY ("AssetId")
);
COMMENT ON TABLE "BurstChecks" IS 'One row per photo burst detection has checked; no row means unchecked. Owned by the BurstDetection work item, which reads the original once when it checks a photo. A file edited in place loses its row, so it is checked again.';
COMMENT ON COLUMN "BurstChecks"."IsCandidate" IS 'The photo has an EXIF capture time, a camera make and model, and a thumbnail; only candidates are grouped. False also when the original could not be read.';
COMMENT ON COLUMN "BurstChecks"."CameraBurstId" IS 'Apple''s BurstUUID from the original''s maker note: photos of one storage config sharing it form one burst. Null when the camera wrote none.';


CREATE TABLE "Bursts" (
    "Id" uuid NOT NULL,
    "PrimaryAssetId" uuid,
    "CreatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_Bursts" PRIMARY KEY ("Id")
);
COMMENT ON TABLE "Bursts" IS 'Groups photos of one storage config taken moments apart, so a flashback shows one memory rather than nine near-identical frames. Written only by the Worker''s BurstDetection work item, which also repairs bursts: one left with fewer than two active members is deleted, and so is one with no members at all.';
COMMENT ON COLUMN "Bursts"."PrimaryAssetId" IS 'The stored cover, the earliest member. SetNull on delete, so deleting the cover''s row (a storage config removal cascading to its assets) cannot fail on the burst; the next BurstDetection run picks a new cover or deletes the burst.';


CREATE TABLE "MediaAssets" (
    "Id" uuid NOT NULL,
    "StorageConfigId" uuid NOT NULL,
    "BurstId" uuid,
    "PairedAssetId" uuid,
    "IsLivePhotoVideo" boolean NOT NULL,
    "FilePath" text NOT NULL,
    "FileName" text NOT NULL,
    "ContentHash" text NOT NULL,
    "DateCaptured" timestamp without time zone,
    "CaptureOffset" integer,
    "CaptureSource" text,
    "CaptureZone" text,
    "Month" integer,
    "Day" integer,
    "Year" integer,
    "MediaType" text NOT NULL,
    "IsSoftDeleted" boolean NOT NULL,
    "SoftDeleteReason" text,
    "LastSeenInStorage" timestamp with time zone NOT NULL,
    "FileModifiedAt" timestamp with time zone NOT NULL,
    "ArrivedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_MediaAssets" PRIMARY KEY ("Id"),
    CONSTRAINT "CK_MediaAssets_SoftDeleteReason" CHECK ("IsSoftDeleted" = ("SoftDeleteReason" IS NOT NULL)),
    CONSTRAINT "FK_MediaAssets_Bursts_BurstId" FOREIGN KEY ("BurstId") REFERENCES "Bursts" ("Id") ON DELETE SET NULL,
    CONSTRAINT "FK_MediaAssets_MediaAssets_PairedAssetId" FOREIGN KEY ("PairedAssetId") REFERENCES "MediaAssets" ("Id") ON DELETE SET NULL,
    CONSTRAINT "FK_MediaAssets_StorageConfigs_StorageConfigId" FOREIGN KEY ("StorageConfigId") REFERENCES "StorageConfigs" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "MediaAssets" IS 'One row per media file, scoped to a storage config. Written ONLY by the Worker — the API never writes media data.';
COMMENT ON COLUMN "MediaAssets"."PairedAssetId" IS 'Live Photo pairing: the photo points at its video. The video is part of the photo, never a memory of its own, and has at most one photo (unique): pairing hands it over, reconciliation soft-deletes it with its photo and leaves a lone copy of it alone. Without its video the photo is shown as a still photo, so SetNull on delete.';
COMMENT ON COLUMN "MediaAssets"."IsLivePhotoVideo" IS 'Whether the row is a Live Photo''s video: set when a photo is paired with it, never cleared, even when the photo lets go of it or is purged. Pairing soft-deletes a video its photo lets go of, and a flagged video crawled alone follows only its photo, so it is never a memory of its own (ADR 0019).';
COMMENT ON COLUMN "MediaAssets"."FilePath" IS 'Path relative to the storage config root. Not to be confused with ProxyFiles.ProxyPath, which is relative to the proxy root.';
COMMENT ON COLUMN "MediaAssets"."ContentHash" IS 'XXHash64 of the file contents. Dedup is deliberately CONFIG-SCOPED: the same bytes under two storage configs are two assets, which is what makes multi-user work. A global unique index on this column alone would break that and must never be added.';
COMMENT ON COLUMN "MediaAssets"."DateCaptured" IS 'The wall-clock time the file records it was captured. NULL when it records none: the asset is undated, never dated by the file''s last-modified time, and is left out of On This Day and burst detection (ADR 0015).';
COMMENT ON COLUMN "MediaAssets"."CaptureOffset" IS 'Seconds east of UTC that the file records with DateCaptured; NULL when it records none. Kept as recorded, even when it disagrees with CaptureZone (ADR 0015).';
COMMENT ON COLUMN "MediaAssets"."CaptureSource" IS 'Which kind of source DateCaptured came from; NULL exactly when DateCaptured is.';
COMMENT ON COLUMN "MediaAssets"."CaptureZone" IS 'IANA time zone at the asset''s position when it was ingested, looked up offline; NULL without a position. Never changes DateCaptured or CaptureOffset.';
COMMENT ON COLUMN "MediaAssets"."Month" IS 'Stored apart from DateCaptured so "On This Day" is an index lookup on (Month, Day) rather than an EXTRACT() scan over every row.';
COMMENT ON COLUMN "MediaAssets"."Day" IS 'See Month — the pair backs IX_MediaAsset_Flashback.';
COMMENT ON COLUMN "MediaAssets"."IsSoftDeleted" IS 'Set by reconciliation when a complete crawl did not find the file, when its path now holds content stored at another path, or when its Live Photo''s photo lets go of it. Soft rather than hard so the user''s interactions survive, and a crawl that finds the file again clears it (auto-restore). SoftDeleteReason says which.';
COMMENT ON COLUMN "MediaAssets"."SoftDeleteReason" IS 'Why the row is soft-deleted, a SoftDeleteReason name. Set with IsSoftDeleted and cleared with it (CK_MediaAssets_SoftDeleteReason), and shown to the owner in the list of soft-deleted assets.';
COMMENT ON COLUMN "MediaAssets"."FileModifiedAt" IS 'The file''s last-modified time as a crawl last saw it, rewritten when a crawl sees another. Orders the Undated section only: never a capture date, and never read by On This Day or burst detection (ADR 0015).';
COMMENT ON COLUMN "MediaAssets"."ArrivedAt" IS 'When the row last entered its state, stamped by the Worker: inserted, took new content, restored or soft-deleted. A list in Settings badges what arrived after the user''s last visit of it (LibraryVisits).';


CREATE TABLE "Interactions" (
    "Id" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "AssetId" uuid NOT NULL,
    "IsStarred" boolean NOT NULL,
    "IsLiked" boolean NOT NULL,
    "HiddenAt" timestamp with time zone,
    "LastViewed" timestamp with time zone,
    "ViewCount" integer NOT NULL,
    CONSTRAINT "PK_Interactions" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_Interactions_MediaAssets_AssetId" FOREIGN KEY ("AssetId") REFERENCES "MediaAssets" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_Interactions_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "Interactions" IS 'Per-user state for one asset. Never shared between users: two people looking at the same file each get their own row. Drives flashback weighting — hidden excludes, starred always includes and sorts first, liked raises DisplayWeight.';
COMMENT ON COLUMN "Interactions"."HiddenAt" IS 'When the user last hid the asset; NULL while it is shown. Orders the user''s hidden memories, newest first.';


CREATE TABLE "Metadata" (
    "AssetId" uuid NOT NULL,
    "Description_Width" integer NOT NULL,
    "Description_Height" integer NOT NULL,
    "Description_Orientation" integer NOT NULL DEFAULT 1,
    "Description_Latitude" double precision,
    "Description_Longitude" double precision,
    "Description_CameraMake" text,
    "Description_CameraModel" text,
    "Description_LensModel" text,
    "Description_DurationInSeconds" integer,
    "Blurhash" text,
    CONSTRAINT "PK_Metadata" PRIMARY KEY ("AssetId"),
    CONSTRAINT "FK_Metadata_MediaAssets_AssetId" FOREIGN KEY ("AssetId") REFERENCES "MediaAssets" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "Metadata" IS 'What a file records in its EXIF, XMP, IPTC, QuickTime or AVI metadata, 1:1 with MediaAsset and keyed by it — there is no separate Id. Populated by MetadataExtractionMiddleware; every field is best-effort, because a file may record none of it.';
COMMENT ON COLUMN "Metadata"."Description_Orientation" IS 'EXIF orientation value, 1-8 (1 = upright, also used when absent or invalid): from the container''s irot and imir for a HEIC, composed in the order its ipma lists them, the video track''s rotation for a video, and the EXIF tag otherwise. Kept as an EXIF value because 5 and 7 combine a rotation with a mirror and cannot be expressed as degrees; a reader converts, and for 5-8 swaps Width/Height. Proxies are already upright and a video''s player applies its own rotation, so rotate neither by it.';
COMMENT ON COLUMN "Metadata"."Blurhash" IS 'BlurHash placeholder string (4x3 components), computed by the Worker from the upright image. Kept here rather than as a proxy file so a response needs no disk read for it. A video''s is computed from its poster. Null for assets ingested before the column existed, which are not backfilled.';


CREATE TABLE "ProxyFiles" (
    "Id" uuid NOT NULL,
    "AssetId" uuid NOT NULL,
    "ProxyPath" text NOT NULL,
    "ProxyType" text NOT NULL,
    "SizeBytes" bigint NOT NULL,
    "CreatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_ProxyFiles" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_ProxyFiles_MediaAssets_AssetId" FOREIGN KEY ("AssetId") REFERENCES "MediaAssets" ("Id") ON DELETE CASCADE
);
COMMENT ON TABLE "ProxyFiles" IS 'One row per generated artefact on the local SSD. An asset has several, but at most one per ProxyType, so of two attempts racing to add the same proxy only one row lands. Written only by ProxyStagingWriter, at the moment the file reaches its final name.';
COMMENT ON COLUMN "ProxyFiles"."ProxyPath" IS 'Path relative to the proxy root, sharded by CONTENT rather than by ingestion attempt so a retry overwrites its own debris instead of stranding it. IProxyDirectoryStrategy is the single place that rule lives.';
COMMENT ON COLUMN "ProxyFiles"."ProxyType" IS 'Thumbnail, WebVideo, FullPreview or CompactPreview, persisted as text. The BlurHash placeholder is not a proxy: it is the Metadata.Blurhash column.';


CREATE INDEX "IX_BurstChecks_CameraBurstId" ON "BurstChecks" ("CameraBurstId");


CREATE INDEX "IX_Bursts_PrimaryAssetId" ON "Bursts" ("PrimaryAssetId");


CREATE INDEX "IX_Interactions_AssetId" ON "Interactions" ("AssetId");


CREATE UNIQUE INDEX "IX_Interactions_UserId_AssetId" ON "Interactions" ("UserId", "AssetId");


CREATE INDEX "IX_Invites_CreatedByUserId" ON "Invites" ("CreatedByUserId");


CREATE UNIQUE INDEX "IX_Invites_TokenHash" ON "Invites" ("TokenHash");


CREATE INDEX "IX_Invites_UsedByUserId" ON "Invites" ("UsedByUserId");


CREATE INDEX "IX_MediaAsset_Flashback" ON "MediaAssets" ("Month", "Day");


CREATE INDEX "IX_MediaAssets_Active" ON "MediaAssets" ("IsSoftDeleted") WHERE "IsSoftDeleted" = false;


CREATE INDEX "IX_MediaAssets_BurstId" ON "MediaAssets" ("BurstId");


CREATE UNIQUE INDEX "IX_MediaAssets_PairedAssetId" ON "MediaAssets" ("PairedAssetId");


CREATE UNIQUE INDEX ix_mediaassets_storageconfigid_contenthash_active ON "MediaAssets" ("StorageConfigId", "ContentHash") WHERE "IsSoftDeleted" = false;


CREATE INDEX ix_mediaassets_storageconfigid_contenthash_softdeleted ON "MediaAssets" ("StorageConfigId", "ContentHash") WHERE "IsSoftDeleted" = true;


CREATE INDEX "IX_MediaAssets_StorageConfigId_DateCaptured" ON "MediaAssets" ("StorageConfigId", "DateCaptured");


CREATE UNIQUE INDEX "IX_MediaAssets_StorageConfigId_FilePath" ON "MediaAssets" ("StorageConfigId", "FilePath");


CREATE UNIQUE INDEX ix_proxyfiles_assetid_proxytype ON "ProxyFiles" ("AssetId", "ProxyType");


CREATE INDEX ix_proxyfiles_proxypath ON "ProxyFiles" ("ProxyPath" text_pattern_ops);


CREATE UNIQUE INDEX ix_proxyorphans_sweepid_proxypath ON "ProxyOrphans" ("SweepId", "ProxyPath");


CREATE UNIQUE INDEX "IX_RefreshTokens_ReplacedById" ON "RefreshTokens" ("ReplacedById");


CREATE UNIQUE INDEX "IX_RefreshTokens_TokenHash" ON "RefreshTokens" ("TokenHash");


CREATE INDEX "IX_RefreshTokens_UserId_ExpiresAt" ON "RefreshTokens" ("UserId", "ExpiresAt");


CREATE INDEX "IX_SignInFailures_ExpiresAt" ON "SignInFailures" ("ExpiresAt");


CREATE UNIQUE INDEX "IX_StorageConfigs_RootPath" ON "StorageConfigs" ("RootPath");


CREATE INDEX "IX_StorageConfigs_UserId" ON "StorageConfigs" ("UserId");


CREATE UNIQUE INDEX ix_users_email ON "Users" ("Email");


CREATE UNIQUE INDEX ix_users_username ON "Users" ("Username");


CREATE INDEX "IX_WorkerPresences_UserId" ON "WorkerPresences" ("UserId");


CREATE INDEX ix_workitems_claim ON "WorkItems" ("RequestedAt") WHERE "Status" = 'Queued';


CREATE UNIQUE INDEX ix_workitems_dedupkey_queued ON "WorkItems" ("DedupKey") WHERE "Status" = 'Queued' AND "DedupKey" IS NOT NULL;


CREATE INDEX ix_workitems_lease ON "WorkItems" ("LeaseUntil") WHERE "Status" = 'Running';


CREATE INDEX "IX_WorkItems_RequestedBy" ON "WorkItems" ("RequestedBy");


CREATE UNIQUE INDEX ix_workitems_storageconfig_running ON "WorkItems" ("StorageConfigId") WHERE "Status" = 'Running' AND "StorageConfigId" IS NOT NULL;


CREATE INDEX "IX_WorkItems_StorageConfigId" ON "WorkItems" ("StorageConfigId");


CREATE INDEX "IX_WorkItems_UpdatedAt" ON "WorkItems" ("UpdatedAt");


ALTER TABLE "BurstChecks" ADD CONSTRAINT "FK_BurstChecks_MediaAssets_AssetId" FOREIGN KEY ("AssetId") REFERENCES "MediaAssets" ("Id") ON DELETE CASCADE;


ALTER TABLE "Bursts" ADD CONSTRAINT "FK_Bursts_MediaAssets_PrimaryAssetId" FOREIGN KEY ("PrimaryAssetId") REFERENCES "MediaAssets" ("Id") ON DELETE SET NULL;
