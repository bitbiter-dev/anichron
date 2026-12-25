# Work queue

Durable Worker work in `WorkItems` (ADR 0008). Code: `Anichron.Core/Work`, `Anichron.Worker/Work`.

Kinds: `WorkKind`, one payload each (`Payloads.cs`). The periodic ones implement `IPeriodicPayload` (`WorkPayloads.PeriodicKinds`); the rest are queued on request, by an admin or a user. All of them in one diagram: [worker-tasks.md](worker-tasks.md).

## Lifecycle

- **Producing:** `IWorkQueue.EnqueueAsync` is the only insert. A `DedupKey` coalesces: while an item with that key is queued, enqueueing returns it.
- **Scope:** an item may carry a `StorageConfigId`. A per-user Worker claims unscoped items and its user's configs; an all-user Worker claims everything.
- **Scheduling:** `WorkScheduler` polls `IWorkScheduleSource`s. A schedule is due when nothing with its key is queued or running and nothing finished within its interval. No timer state, so overdue work runs right after downtime.
  - **Intervals** are stored per kind in `WorkScheduleIntervals` (ADR 0023) and read at every tick, so a change applies at the next one. Their bounds are `WorkScheduleInterval.MinHours` and `MaxHours`. An admin sets one through `PUT admin/work-schedules/{kind}` (`IWorkScheduleService`).
  - **One due rule:** `ScheduleTiming` applies it to what `IWorkItemReader.ScheduleRunsAsync` answers for a tick's keys in one query. The admin's `IWorkScheduleReader` uses both, with keys from `ScheduleKeys`.
- **Executing:** `WorkExecutor` claims the oldest eligible item (`FOR UPDATE SKIP LOCKED`) under a lease that a heartbeat extends.
  - Every write about a running item is fenced by `(Id, Attempt)`.
  - **At most one item per storage config runs at a time, across all Workers.** A partial unique index backs the claim.
  - **Self-stop:** an attempt whose heartbeats have not reached the database for half a lease (`WorkerSettings.SelfStopAfter()`), counted from the send of its last one or of its claim, cancels itself, so no two attempts touch one config's files at once. `WorkerSettings.Validate` bounds `WorkLeaseSeconds` by the heartbeat and the poll.
  - **Cancel grace** (ADR 0026): an attempt whose handler has not ended `WorkCancelGraceSeconds` after its first cancel request, self-stop or lost heartbeat is given up. The heartbeat stops, nothing more is written, and `WorkerStop.GiveUp` stops the host, which exits non-zero, or ends the process at an exit deadline within the lease. `WorkerSettings.Validate` bounds the grace by the lease.
  - An expired lease requeues the item and counts a stall; the `WorkMaxStalls`th fails it. A shutdown releases it without a stall. A handler exception fails it; there are no retries.
  - A Worker claims only the kinds it knows.
- **Presence:** each Worker upserts its `WorkerPresences` row every poll (`WorkerPresenceBeat`), keyed by its claimant name (`WorkerName`), with its user, or null for all, and a lease. A graceful stop ends the lease after the beat loop.
  - Giving up an item ends the beat loop, which then snapshots that item's kind and owner on the row instead, unless the exit deadline comes first (`WorkerPresenceBeat`); the next beat clears them. `GET admin/workers` sends them as `abandoned` while the Worker is not running, and the Workers card says to restart it.
  - It counts as running while the lease holds, so it stops counting when its items' leases become recoverable. The API compares the lease with its own clock: Workers and API need synchronised clocks, as lease recovery already does.
  - `GET /api/v1/admin/workers` lists them (`IWorkerPresenceReader`). The picker's `served` is `WorkerCoverage.Serves`, the claim's scope rule restated over the running Workers.
  - A running Worker's `current` item is the `Running` item whose `ClaimedBy` is its name and whose lease holds, the latest started first. `ClaimedBy` and the presence name both come from `WorkerName.Of`.
  - Each beat carries the proxy disk's free bytes while it is short of space for that Worker (`ProxyDiskSpace.IsShort`), else null. A measurement that fails costs only the figure, never the beat.
  - `GET admin/workers` sends it as `shortOfSpaceFreeBytes` while the Worker runs, and the Workers band warns with the lowest (`features/admin/proxy-disk.ts`). `healthz` reports `proxyStorage` as `degraded` while any running Worker has one (`IsProxyDiskShortAsync`).
  - A stable `hostname:` keeps the name across a container recreate. `WorkItemRetention` forgets rows expired past retention.
- **Superseded:** an item handed back (release or recovery) while another with its key is queued ends `Cancelled`.
- **Queueing work:** a queueable kind is a per-config kind an admin queues, one whose payload implements `IQueueablePayload<TSelf>` (`QueueableWork`). An admin queues it for an enabled storage config through `POST /api/v1/admin/work-items`; the picker leaves disabled configs out.
  - It is a requested item at the back of the queue. It shares the scheduled item's `DedupKey`, so it coalesces into a queued one and counts as the scheduled run.
  - The item group `Active` is GLOSSARY's **Running and up next**.
  - Work for a disabled storage config is refused at the insert (`EfWorkQueue`), and the request answers `404`.
  - A request that coalesces answers `200` with that item, and the dialog leads to its card.
- **Cancelling:** `POST /api/v1/admin/work-items/{id}/cancel` through `EfWorkItemCanceller`.
  - A queued item ends `Cancelled` at once. A running one gets a request that the heartbeat passes to the handler, and ends `Cancelled` with partial progress. If its handler ignores the request past the cancel grace, its Worker exits and lease recovery ends it `Cancelled`.
  - A requested item is never queued again: release and lease recovery end it `Cancelled`, even at the stall limit.
  - A cancelled periodic item counts as that run, so the scheduler does not undo the cancel.
- **Admin view:** list, counts, detail and a Server-Sent Events stream keyed on `UpdatedAt`. Every page carries `streamFrom`, the point to subscribe from, so nothing is missed. The document names `WorkKind`, `WorkItemStatus` and `WorkItemGroup` by their names (`EnumDocumentTransformer`).
  - The list takes a required `group` and pages it by keyset (`KeysetCursor`, `next`; pattern: `media-reads.md`). `Active`: every running item on the first page, then queued items, each oldest `RequestedAt` first, the claim's order (`KeysetPage.PageOldestFirst`). `Finished`: latest `FinishedAt` first. Ties go by id (`EfWorkItemReader`).
  - `counts` returns each group's size, for the bands' counts and folds.
  - The API, and the Worker's scheduler, read items only through `IWorkItemReader`, whose one projection joins the requester's and the config owner's usernames. Its `CurrentByClaimantAsync` gives `IWorkerPresenceReader` each Worker's current item; `ScheduleRunsAsync` reads the latest finish and active item per schedule key. A deleted requester reads as scheduled.
  - The result is sent as its kind's record, discriminated by `kind` (`WorkResultJson`, `WorkResultDocumentTransformer`).
  - The screen names every field through a presenter per kind (`features/admin/work-queue/results.ts`), except a crawl's, which a placement table puts on four cards (`crawl.ts`). A collapsed card sums the result up in one line (`summary.ts`), led by the kind's main count (`mainCounts`). An unplaced or unnamed field, or a kind without a main count or summary, fails `typecheck`.
- **Admin screen:** Workers, Running and up next, Schedules, and Finished, each a `Folded` band showing its first rows on every visit. The route's loader starts both groups' first batches and the counts; more load on scroll, only while a section shows whole.
  - Events go to one live map beside the batches, never into them. A group's rows are both, by id: the later `UpdatedAt` wins, on a tie the event, and an item shows in the group of its winning status, in that group's server order. One past a group's loaded tail waits for its batch, unless shown (`features/admin/work-queue/cache.ts`).
  - The stream follows the earlier of the two first pages' `streamFrom`. An event for an item that is not running refetches the counts.
  - Schedules come from `GET admin/work-schedules`; a line no running Worker serves sorts first (`use-schedules.ts`).
  - Queue work's "Show", a Worker's item link, a schedule's "Now" and `?item=<id>` (a folder's "Stopping…" on a person's screen) show whole the section holding the item and open it (`use-sections.ts`).
- **Retention:** `WorkItemRetention` deletes finished items after `WorkItemRetentionDays`, keeping each periodic kind's latest finished item per `DedupKey` so a schedule's last finish lives in `WorkItems`. It also forgets Workers no longer running.

## Stopping a storage config

An admin disables, enables or removes a config through `admin/storage-configs` (`StorageConfigEndpoints`), each through `IStorageConfigStopper`; an enable that went ahead queues a crawl (`AdminStorageConfigService.EnableAsync`).

- `EfStorageConfigStopper` runs each in one transaction that locks the config row. A stop marks it disabled (and removing), cancels its work through `IWorkItemCanceller.CancelForConfigAsync`, and, when removing with nothing running, deletes it. What to write and answer is `StopDecision`.
- **Lock order: user, then config, then item.** Every write that locks more than one of them follows it, or passes over locked rows so it never waits. `LockOrderTests` has a test per known cycle; a new locker adds its own.
  - A write locking a user or config before its own row does so through `LockOrder`. These take their own locks, in the same order: `EfStorageConfigStopper`, `EfStorageConfigRemovals`, the claim (`EfWorkItemStore`) and `EfUserRepository.ChangeAccountAsync`.
  - The claim share-locks the configs with queued work before an item, and passes over a config that is locked, such as one being stopped.
  - A release or a recovered lease returns each item in a transaction of its own, so it holds one item's locks at a time (`EfWorkItemStore.TryReturnToQueueAsync`). A recovery that keeps colliding is logged and left for the next tick.
  - The removal tick (`IStorageConfigRemovals.CompleteAsync`) and retention (`DeleteFinishedBeforeAsync`) pass over locked rows; the next run picks them up.
- An enqueue of a scoped kind holds its config's lock while it inserts, so it either commits before the stop or sees the config disabled and is refused.
- A config with a running item is **stopping**: its memories no longer show and nothing new starts. The API derives it from the running item (`StorageConfigRowReader`); the screen polls until it settles. Any action on a stopping config answers `409` `storage_config_stopping`, except a repeated remove, which answers it as stopping.
- Deleting a user (`AdminUserService.DeleteAsync`) goes through `IUserStopper.StopUserAsync`: one transaction locks the user row, then, in id order, its configs and those of every item the user requested. It disables the user's own and cancels their work, and deletes the user (cascading to its configs) only when nothing still runs; otherwise it commits the stop and answers `409` `user_work_running`.
- A stopping removal completes at the Worker's next tick (`WorkScheduler`, `IStorageConfigRemovals.CompleteAsync`), so a remove whose row is gone before it is read answers `204`. The delete cascades to the config's assets and work items.

## Adding a kind

1. A `WorkKind` value.
2. A payload record in Core implementing `IWorkPayload<TResult>` (static `Kind`, optional `DedupKey`), and its result record in Core deriving from `WorkResult` (`Results.cs`), data only, with no `Kind` property. `WorkResults` reads the pairing from the payload. Renaming a result record field requires a data migration: stored `Result` JSON rows use the C# property name as the JSON key.
3. An `IWorkHandler<TPayload, TResult>` in the Worker, registered with `AddWorkHandler`.
4. The result's field names and summary strings in `en.json`, its presenter and main count in `features/admin/work-queue/results.ts` and its summary in `summary.ts`; `typecheck` fails until all exist.
5. If periodic: the payload implements `IPeriodicPayload`; the `migrate` command inserts its `WorkScheduleIntervals` row from `DefaultIntervalHours`. `AddWorkHandler` registers its schedule source. A per-config kind implements `IStorageConfigPayload<TSelf>`, which extends `IPeriodicPayload`; to let an admin queue it too, `IQueueablePayload<TSelf>`. A single-schedule payload needs a parameterless constructor (`WorkPayloads.SingleOf`).
6. Add it to the diagram: [worker-tasks.md](worker-tasks.md), "Overview".

`WorkHandlerRegistry` fails startup unless every kind has exactly one payload and one handler.

**Handler contract:** delivery is at least once. A run starts from scratch, converges, and its side effects are safe to repeat. The returned result becomes `Result`, stored by `WorkJson` without a discriminator; null records none, as when the item's storage config is missing or disabled. Progress is counts only (`IWorkProgress`), never text.

**Crawl result** (`CrawlResult`; a Live Photo is one item):

- `found`: items the walk queued. `processed`: items handled without an error, unchanged ones included. `failed`: items whose ingestion failed, on the retry pass too unless the file was broken. `waitingForSpace`: items neither, whose proxies wait for space (`ingestion.md`, "Proxy space"). Progress is all three of `found`.
- `skippedFailing`: items that keep failing and are not due again (`ingestion.md`, "Failing files"). The result carries counts only, never paths.
- `ingested`: processed items whose content was read: classified `New`, `ContentChanged` or `AutoRestoredContentChanged`.
- `skippedLinks` and `skippedUnsupported`: links and refused media files (`ingestion.md`, "Crawl"), and files with no media type, that the walk reached. Excluded entries are never counted.
- `duplicates` and `reconciliation`: the duplicate report (null when it failed) and the rows soft-deleted or auto-restored, with why missing files were not looked for (`MissingFileSkip`, sent by name).

## Proxy sweeps

Orphaned proxy files are reported, never deleted unattended.

1. `POST /api/v1/admin/proxy-sweeps` enqueues a `ProxySweep`. It records in `ProxyOrphans` every file under the proxy root that no `ProxyFile` row references (soft-deleted assets' included) and that is older than an hour.
2. `GET .../{sweepId}/orphans` pages the report.
3. `POST .../{sweepId}/deletions` enqueues one `ProxyDeletion` per enabled config the orphans name, plus one unscoped item for the rest (`ProxyDeletionPlan`). A scoped item the queue refuses, its config disabled or removed meanwhile, joins the unscoped one.
   - Both predicates live in `StorageConfigIds`: deletions scope to `EnabledIds`, which matches what `EfWorkQueue` accepts. The report's `configsGone` counts configs missing from `ExistingIds`: a disabled config is not gone, but its orphans are deleted unscoped.
4. `ProxyDeletionHandler` re-checks each orphan just before deleting it (still unreferenced, present, same size and write time) and records the outcome. It removes an emptied content folder, never a shard folder.

## Purges

`AssetPurgeHandler` forgets a config's soft-deleted assets, in batches (`AssetPurge.cs`). A missing or disabled config is skipped.

1. One statement deletes the rows still soft-deleted and returns their proxy paths (`EfAssetPurgeStore.DeleteSoftDeletedAsync`). Cascades remove the rest; a row restored meanwhile keeps its files.
2. Ids still present were restored; the rest not purged are already gone, as on a retry.
3. Each returned path that no `ProxyFile` row references is deleted with its emptied content folder (`ProxyFileRemover`, shared with `ProxyDeletionHandler`). A crash between the steps leaves orphans for the proxy sweep.
4. The next `BurstDetection` repairs bursts.
