# Mutation scope: 100% over code that can carry a signal

Status: accepted

## Decision

The mutation target is **100%**. The scope leaves out only code whose mutants no unit test can kill and pure wiring. Everything else stays in, and anything that survives there is a missing test.

## Why

A target of 100% holds only when every mutant in scope can carry a signal. A mutant no unit test can kill would force a lower target, or tests that pin wiring.

## Rejected

- **Killing wiring's mutants:** the host booted against real PostgreSQL in the required job, and re-run for nearly every mutant, to assert that a service is registered.
- **Excluding only generated code, under a target below 100:** survivors hide in the slack (`docs/mutation-testing.md`, "Why there is no slack").

## The rule

A file may be excluded only when one of these holds:

1. **Generated and append-only**: `Migrations/**`.
2. **Pure wiring**: registration, configuration binding and host composition, with **no branching logic** (no `if`, `?:`, `??`, loop or exception filter). Logic found in such a file is extracted, with its tests, before the file is listed.
3. **Only reachable through a real process or a real database**, and holds nothing beyond that adapter.
4. **Test support**: a library only test projects reference. It is tested by its own `*.Tests.Unit` project instead, because a mutated helper makes every test that uses it wait out its time limit.

Exclusions are listed **one by one, by path**, never by wildcard. A wiring file grows logic, and a filename pattern would silently stop mutating it.

## Files (`mutate` in `src/stryker-config.json`)

| File | Rule | Note |
| --- | --- | --- |
| `Migrations/**` | 1 | |
| `Anichron.API/Program.cs` | 2 | Host composition |
| `Anichron.Worker/Program.cs` | 2 | Host composition |
| `Anichron.Tools/Program.cs` | 2 | Builds the real seams and signal registrations; the dispatch is `ToolCommand`, in scope |
| `Anichron.Tools/Terminal/SystemConsole.cs` | 3 | `IConsole` over `System.Console` |
| `Anichron.Core/Data/AnichronDbContextFactory.cs` | 2 | EF design-time tools only |
| `Anichron.Worker/Ingestion/Proxy/SystemProcessLauncher.cs` | 3 | `IProcessLauncher` over `System.Diagnostics.Process` |
| `Anichron.API/Infrastructure/DatabaseStartupExtensions.cs` | 2 | The `migrate` command's host and sequencing; the retry is `DatabaseStartupRetry`, in scope |
| `Anichron.Infrastructure/Configuration/AppConfigurationExtensions.cs` | 2 | Loads `app.ini`; each host's defaults (`ApiIniDefaults`, `WorkerIniDefaults`) are in scope |
| `Anichron.Testing/**` | 4 | Also sets `IsMutationTarget` to `false` (ADR 0010) |
| `Anichron.OpenApiGenerator/**` | 2 | Not shipped; `ApiDocumentTests` checks its output. Sets `IsMutationTarget` to `false` |
| `Anichron.Infrastructure/Data/DatabaseFacadeExtensions.cs` | 3 | Advisory-lock SQL and the read of the migration history; the polling loop is `AdvisoryLockMigrator` and the history check `UnknownMigrationsException`, both in scope |

## Calls (`ignore-methods`)

| Pattern | Why |
| --- | --- |
| `Log.*` | Source-generated `[LoggerMessage]` calls. Asserting log output tests the framework. |
| `*BeginScope` | Logging scopes, on the same grounds. |
| `UnreachableException.ctor` | The default arm of an exhaustive switch. |

## Individual sites (`// Stryker disable once <Mutator>`)

The directive stays bare; its reason is a row here, naming the type it is in. Directives with the same reason share a row. `scripts/mutation-guard.sh` checks only that the type is named; review checks every directive has its reason.

| Site | Why no input can tell the mutant apart |
| --- | --- |
| `CryptographicOperations.ZeroMemory` in the `finally` of `Argon2PasswordHasher` and `PwnedPasswordClient` | Clears a buffer nothing reads again. Suppressed per site, because `PasswordHasher`'s timing-equalising `ZeroMemory(...)` is killable and stays in. |
| `ProxyAdmission`: the block of the catch that reads no length from a video's broken header | An emptied block returns the default, `null`, which is what the block returns. |
| `FileIngestionPipeline`: channel capacity, the `BoundedChannelOptions` initialiser, `SingleWriter = true` | Throughput only. Any capacity, 0 included, gives the same results. |
| `= string.Empty` on `User`, `Invite`, `MediaAsset`, `ProxyFile`, `RefreshToken`, `UserStorageConfig`, `JwtSettings`, `WorkerSettings.User` and `WorkerSettings.RootPath` | Placeholders for nullable analysis; every real instance assigns them. |
| `Positions.Of`: the `catch` block | MetadataExtractor returns `null` instead of throwing. It stays as a guard against a library change. |
| `ProxyStore.OpenRead`, `TestbedCli`'s JSON read, `ReleaseGitHubPort.ReleaseAsync` and `ReleaseRecord.Parse`: the `catch` block | Returns `null`, like an emptied block. The rewrite that avoids it breaks S108. |
| `Frames.GetOrientation`: the `>= ExifOrientation.Upright` bound | `>` changes only tag 1, which falls back to `Upright`, also 1. |
| `FileIngestionPipeline`: the `"*"` search pattern | .NET treats `""` as match-all too. |
| `OriginalFile.Dispose`: `GC.SuppressFinalize` | No type that derives from it has a finalizer, so there is nothing to suppress. |
| `ServiceCollectionExtensions.AddAuthServices`: `AddSingleton(TimeProvider.System)` | The resilience handler `TryAdd`s the same instance. |
| `BurstDetectionHandler.Thumbnail`: `First` | Only candidates reach it, and a candidate always has a thumbnail. |
| `CompactPreviewHandler.ConvertAsync`: `Single` | Its query loads only assets with a `FullPreview`, and the unique index allows one. |
| `AnichronDbContext` (`base.OnModelCreating`) and the model configurations `AssetInteractionConfiguration`, `MediaAssetConfiguration`, `MetadataConfiguration`, `ProxyFileConfiguration`, `RefreshTokenConfiguration`, `UserStorageConfigConfiguration`: relationships and indexes that restate EF conventions | Removing them leaves the DDL unchanged; the `docs/schema.sql` test catches convention drift. |

## Members that need real PostgreSQL (`// Stryker disable all` on each member)

Tested in `Anichron.Tests.Integration`, which is outside the Stryker run. Never tested on a substitute engine such as SQLite: it differs exactly where this model relies on PostgreSQL.

| Member | Needs |
| --- | --- |
| `AnichronDbContext.ExecuteInTransactionAsync` | Real transactions |
| `EfRefreshTokenRepository.RevokeAllActiveByUserIdAsync`, `DeleteExpiredAsync` | `ExecuteUpdate`/`ExecuteDelete` |
| `EfRefreshTokenRepository.RevokeIfActiveAsync` | `ExecuteUpdate` on the `RevokedAt IS NULL` guard, ordered by the row lock `RotateAsync` takes, then a read of the successor it lost to |
| `EfRefreshTokenRepository.RotateAsync` | A transaction, and row locking on the `RevokedAt IS NULL` guard, so two refreshes cannot both rotate a token (ADR 0017); what to rotate is `TokenService`, in scope |
| `EfBurstRepository.DeleteMemberlessAsync` | `ExecuteDelete` |
| `EfMediaAssetRepository.SoftDeleteAsync` (batched) | `ExecuteUpdate`; which rows are missing is `MissingFileSweep`, in scope |
| `EfWorkQueue.TryInsertAsync`, `SaveAndCommitAsync`, `TrySaveAsync` | The partial unique index on `DedupKey`, and a transaction around the insert and its row locks; the item's scope is `NewItem`, in scope |
| `LockOrder.LockRequesterThenConfigAsync`, `LockUserThenConfigsOfAsync`, `LockUserAsync` | `FOR KEY SHARE` on the user, then `FOR SHARE` on the item's config or `FOR KEY SHARE` on the configs holding the assets |
| `EfInteractionTransaction.RunAsync` | A transaction around an interaction write and its row locks; the write is `EfAssetInteractionWriter`, in scope |
| `EfWorkItemCanceller.CancelAsync`, `CancelForConfigAsync`, `CancelWhereAsync` | Raw SQL and row locking; what to answer is `CancelStatuses`, in scope |
| `EfStorageConfigStopper.StopAsync`, `EnableAsync`, `LockAsync` | A transaction and `FOR UPDATE` on the config; what to write and answer is `StopDecision`, in scope |
| `EfStorageConfigStopper.StopUserAsync` | A transaction and `FOR UPDATE` on the user, its configs and those of every item it requested; what to answer is `StopDecision.UserWritten`, in scope |
| `EfUserRepository.ChangeAccountAsync` | A transaction and `FOR NO KEY UPDATE` on the user, so account changes queue (ADR 0031); what each change writes is its service, in scope |
| `EfStorageConfigRemovals.CompleteAsync` | Raw SQL deleting, `FOR UPDATE SKIP LOCKED`, under a `NOT EXISTS` on running work |
| `EfProxyOrphanStore.RecordAsync` | Raw SQL with `ON CONFLICT`; which files are orphans is `ProxySweepHandler`, in scope |
| `EfAssetPurgeStore.DeleteSoftDeletedAsync` | A data-modifying CTE whose `SELECT` sees the rows the cascade removes; what the counts and files are is `AssetPurgeHandler`, in scope |
| `EfWorkItemStore` and its `Running`/`Expired` filters | `SKIP LOCKED` row locks, a transaction per return to the queue, fenced `ExecuteUpdate`, a raw SQL delete |
| `EfWorkScheduleIntervalRepository.InsertMissingAsync` | Raw SQL with `ON CONFLICT DO NOTHING`; which rows it inserts is `WorkPayloads.DefaultIntervals`, in scope |
| `EfWorkerPresenceStore.BeatAsync` | Raw SQL with `ON CONFLICT ... DO UPDATE`; what a beat holds is `WorkerPresenceBeat`, in scope |
| `EfWorkerPresenceStore.StopAsync`, `DeleteExpiredBeforeAsync` | `ExecuteUpdate`/`ExecuteDelete`, the stop's snapshot of a given-up item included; when they run, and which item, is `WorkerPresenceBeat` and `WorkItemRetentionHandler`, in scope |
| `EfSignInFailures.RecordAsync` | Raw SQL with `ON CONFLICT ... DO UPDATE` and `ExecuteDelete`; what a count answers is `SignInPolicy`, in scope |
| `EfSignInFailures.ClearAsync` | `ExecuteDelete`; when it runs is `AuthService` and `PasswordResetService`, in scope |
| `RuntimeRole.ThrowIfPrivilegedAsync`, `EnsureAsync`, and `Command` and `Parameter`, which build only its commands | Role DDL, grants and the cluster's `pg_roles`; whether the settings can make the role is `RuntimeRoleSettings`, and the password's verifier `ScramVerifier`, both in scope |
| `EfLibraryVisitWriter.MarkVisitedAsync` | Raw SQL with `ON CONFLICT ... DO UPDATE`; which list a request names is `EnumSlugs`, in scope |

## Members that need Linux (`// Stryker disable all` on each member)

Tested in `Anichron.Tests.Integration` on a real file system, skipped off Linux.

| Member | Needs |
| --- | --- |
| `ProcOriginalFiles.Open`, its held file's members, and `LinuxFiles` | An open file's real path and reopening through `/proc`, an open that never waits, a file's mode; what the path, the mode and an error mean is `OriginalPath` and `LinuxFileCodes`, in scope |

## Consequences

- Every surviving mutant in scope is a missing test or a missing row here. A directive whose reason no row gives is a review finding.
- `Anichron.API/Infrastructure/ServiceCollectionExtensions.cs` stays in scope although it is wiring: its security configuration is cheap to kill.
- `Log.*` hides a few mutants that tests do kill. The tests stay.
- Changing the scope changes the mutant set, so compare runs only within one configuration.
- A directive binds to the next syntax node, so each member carries its own.
- Mutants in `static readonly` initialisers and EF's cached model flip between runs. Build such data in a property or method, and model tests use `EnableServiceProviderCaching(false)`.
- No slack below 100: `docs/mutation-testing.md`, "Why there is no slack".
