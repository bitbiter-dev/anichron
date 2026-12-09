using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Work;
using Microsoft.EntityFrameworkCore;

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

internal sealed class StubClock(Instant now) : IClock
{
    public Instant Now { get; set; } = now;

    public Instant GetCurrentInstant() => Now;
}

internal sealed class WorkDatabase(string connectionString) : IDbContextFactory<AnichronDbContext>
{
    public static readonly Instant Start = Instant.FromUtc(2026, 10, 18, 9, 0);

    public StubClock Clock { get; } = new(Start);

    public EfWorkItemStore Store => new(this);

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

    public async Task<Enqueued?> TryEnqueueAsync<TPayload>(TPayload payload, CancellationToken ct)
        where TPayload : IWorkPayload
    {
        await using var db = CreateDbContext();
        return await new EfWorkQueue(db, Clock, new TimeOrderedGuidFactory()).EnqueueAsync(payload, null, ct);
    }

    public async Task<StopOutcome> StopAsync(Guid storageConfigId, StopAction action, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        var stopper = new EfStorageConfigStopper(
            db, new EfWorkItemReader(db), new EfWorkItemCanceller(db, Clock), new EfStorageConfigRemovals(db));
        return await stopper.StopAsync(storageConfigId, action, ct);
    }

    public async Task<EnableOutcome> EnableAsync(Guid storageConfigId, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        var stopper = new EfStorageConfigStopper(
            db, new EfWorkItemReader(db), new EfWorkItemCanceller(db, Clock), new EfStorageConfigRemovals(db));
        return await stopper.EnableAsync(storageConfigId, ct);
    }

    public async Task<int> CompleteRemovalsAsync(Guid? storageConfigId, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        return await new EfStorageConfigRemovals(db).CompleteAsync(storageConfigId, ct);
    }

    public async Task<Guid> ConfigAsync(string name, CancellationToken ct)
    {
        await using var db = CreateDbContext();
        var user = new User { Id = Guid.NewGuid(), Username = name, Email = $"{name}@example.com", PasswordHash = "hash" };
        var config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = user.Id, RootPath = $"/data/originals/{name}" };
        db.Users.Add(user);
        db.StorageConfigs.Add(config);
        await db.SaveChangesAsync(ct);
        return config.Id;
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
