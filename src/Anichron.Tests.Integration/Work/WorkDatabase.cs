using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Domain;
using Anichron.Worker.Work;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Anichron.Tests.Integration.Work;

public sealed record UnkeyedPayload(int Number) : IWorkPayload
{
    public static WorkKind Kind => WorkKind.TokenCleanup;
}

public sealed record KeyedPayload(string Key) : IWorkPayload
{
    public static WorkKind Kind => WorkKind.TokenCleanup;

    string IWorkPayload.DedupKey => Key;
}

public sealed record KeyedScopedPayload(Guid ConfigId, string Key) : IWorkPayload
{
    public static WorkKind Kind => WorkKind.TokenCleanup;

    Guid? IWorkPayload.StorageConfigId => ConfigId;

    string IWorkPayload.DedupKey => Key;
}

internal sealed class StubClock(Instant now) : IClock
{
    public Instant Now { get; set; } = now;

    public Instant GetCurrentInstant() => Now;
}

internal sealed class WorkDatabase(string connectionString) : IDbContextFactory<AnichronDbContext>
{
    public static readonly Instant Start = Instant.FromUtc(2026, 10, 18, 9, 0);

    public string ConnectionString => connectionString;

    public StubClock Clock { get; } = new(Start);

    public FakeLogger<EfWorkItemStore> StoreLog { get; } = new();

    public EfWorkItemStore Store => new(this, StoreLog);

    public EfWorkerPresenceStore Presences => new(this);

    public static async Task<WorkDatabase> CreateAsync(PostgresServer server, CancellationToken ct)
        => new(await server.CreateMigratedDatabaseAsync(ct));

    public AnichronDbContext CreateDbContext() => PostgresServer.Context(connectionString);

    public async Task<Guid> EnqueueAsync<TPayload>(TPayload payload, CancellationToken ct)
        where TPayload : IWorkPayload
    {
        await using var db = CreateDbContext();
        return (await new EfWorkQueue(db, Clock, new TimeOrderedGuidFactory()).EnqueueAsync(payload, null, ct))!.Id;
    }

    public async Task<CancelOutcome> CancelAsync(Guid id, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await new EfWorkItemCanceller(db, Clock).CancelAsync(id, ct);
    }

    public async Task<Enqueued?> TryEnqueueAsync<TPayload>(TPayload payload, CancellationToken ct, Guid? requestedBy = null)
        where TPayload : IWorkPayload
    {
        await using var db = CreateDbContext();
        return await new EfWorkQueue(db, Clock, new TimeOrderedGuidFactory()).EnqueueAsync(payload, requestedBy, ct);
    }

    public async Task<StopOutcome> StopAsync(Guid storageConfigId, StopAction action, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await Stopper(db).StopAsync(storageConfigId, action, ct);
    }

    public async Task<EnableOutcome> EnableAsync(Guid storageConfigId, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await Stopper(db).EnableAsync(storageConfigId, ct);
    }

    public async Task<UserStopOutcome> StopUserAsync(Guid userId, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await Stopper(db).StopUserAsync(userId, ct);
    }

    private EfStorageConfigStopper Stopper(AnichronDbContext db)
        => new(db, new EfWorkItemReader(db), new EfWorkItemCanceller(db, Clock), new EfStorageConfigRemovals(db));

    public async Task<int> CompleteRemovalsAsync(Guid? storageConfigId, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await new EfStorageConfigRemovals(db).CompleteAsync(storageConfigId, ct);
    }

    public async Task<Guid> ConfigAsync(string name, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        var user = TestUsers.New(id: Guid.NewGuid(), username: name, email: $"{name}@example.com", passwordHash: "hash");
        var config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = user.Id, RootPath = $"/data/originals/{name}" };
        db.Users.Add(user);
        db.StorageConfigs.Add(config);
        await db.SaveChangesAsync(ct);
        return config.Id;
    }

    public async Task<(Guid User, Guid[] Configs)> UserWithConfigsAsync(string name, int configs, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        var user = TestUsers.New(id: Guid.NewGuid(), username: name, email: $"{name}@example.com", passwordHash: "hash");
        var ids = Enumerable.Range(0, configs).Select(_ => Guid.NewGuid()).ToArray();
        db.Users.Add(user);
        db.StorageConfigs.AddRange(ids.Select((id, i) => new UserStorageConfig { Id = id, UserId = user.Id, RootPath = $"/data/originals/{name}/{i}" }));
        await db.SaveChangesAsync(ct);
        return (user.Id, ids);
    }

    public async Task<Guid> UserWithConfigsInOrderAsync(string name, Guid[] configs, CancellationToken ct)
    {
        var (user, _) = await UserWithConfigsAsync(name, 0, ct);
        for (var i = 0; i < configs.Length; i++)
        {
            await using var db = CreateDbContext();
            db.StorageConfigs.Add(new UserStorageConfig { Id = configs[i], UserId = user, RootPath = $"/data/originals/{name}/{i}" });
            await db.SaveChangesAsync(ct);
        }

        return user;
    }

    public async Task MarkRemovingAsync(Guid storageConfigId, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        await db.StorageConfigs.Where(c => c.Id == storageConfigId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsDisabled, true).SetProperty(c => c.IsRemoving, true), ct);
    }

    public async Task DeleteItemAndVacuumAsync(PostgresServer server, Guid id, CancellationToken ct)
    {
        await using (var db = CreateDbContext())
            await db.WorkItems.Where(w => w.Id == id).ExecuteDeleteAsync(ct);
        await using var owner = PostgresServer.Context(server.AsOwner(connectionString));
        await owner.Database.ExecuteSqlRawAsync("""VACUUM "WorkItems" """, ct);
    }

    public async Task<Guid> AssetAsync(Guid storageConfigId, string name, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        var id = Guid.NewGuid();
        db.MediaAssets.Add(new MediaAsset
        {
            Id = id,
            StorageConfigId = storageConfigId,
            FilePath = name,
            FileName = name,
            ContentHash = name,
            MediaType = MediaType.Image,
        });
        await db.SaveChangesAsync(ct);
        return id;
    }

    public async Task<InteractionState?> ApplyAsync(Guid userId, Guid assetId, InteractionChange change, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await InteractionWriter(db).ApplyAsync(userId, assetId, change, ct);
    }

    public async Task<IReadOnlyList<Guid>> SetHiddenAsync(Guid userId, IReadOnlyCollection<Guid> assetIds, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await InteractionWriter(db).SetHiddenAsync(userId, assetIds, true, ct);
    }

    private EfAssetInteractionWriter InteractionWriter(AnichronDbContext db)
        => new(db, new FakeTimeProvider(Clock.Now.ToDateTimeOffset()));

    public async Task<List<AssetInteraction>> InteractionsAsync(CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await db.Interactions.IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
    }

    public async Task<bool> UserExistsAsync(Guid id, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await db.Users.AnyAsync(u => u.Id == id, ct);
    }

    public async Task<List<Guid>> AssetConfigsAsync(CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await db.MediaAssets.IgnoreQueryFilters().Select(a => a.StorageConfigId).ToListAsync(ct);
    }

    public async Task<UserStorageConfig?> FindConfigAsync(Guid id, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await db.StorageConfigs.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task<WorkItem> ItemAsync(Guid id, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await db.WorkItems.AsNoTracking().SingleAsync(w => w.Id == id, ct);
    }

    public async Task<List<WorkItem>> ItemsAsync(CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await db.WorkItems.AsNoTracking().OrderBy(w => w.RequestedAt).ToListAsync(ct);
    }
}
