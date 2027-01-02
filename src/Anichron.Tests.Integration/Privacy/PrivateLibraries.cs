using Anichron.Core;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Domain;
using Anichron.Worker.Ingestion.Proxy;
using Microsoft.EntityFrameworkCore;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Tests.Integration.Privacy;

internal enum TraceKind
{
    Id = 0,
    FileName = 1,
    Hash = 2,
    Blurhash = 3,
}

/// <summary>A text that gives an asset or a burst away.</summary>
/// <param name="Name">What the test calls the asset or burst.</param>
/// <param name="Kind">What the text is of it.</param>
/// <param name="Text">The text.</param>
internal sealed record Trace(string Name, TraceKind Kind, string Text);

/// <summary>
/// Mira's library, with every state an asset can be in, beside Noah's two photos and an admin without any, and the
/// proxies of both libraries.
/// </summary>
internal sealed class PrivateLibraries
{
    public const string OwnerName = "mira";

    private static readonly LocalDate day = new(2026, 7, 4);
    private static readonly Instant seeded = Instant.FromUtc(2026, 12, 1, 9, 0);

    private readonly List<Trace> traces = [];
    private readonly Dictionary<string, MediaAsset> assets = [];
    private readonly Guid othersConfig = Guid.NewGuid();

    public PrivateLibraries()
    {
        Add("beach", OwnersConfig, 2020);
        Add("hidden", OwnersConfig, 2021);
        Add("undated", OwnersConfig, year: null);
        Add("removed", OwnersConfig, 2019, asset =>
        {
            asset.IsSoftDeleted = true;
            asset.SoftDeleteReason = SoftDeleteReason.Missing;
        });
        Add("burst cover", OwnersConfig, 2022, asset => asset.BurstId = Burst);
        Add("burst second", OwnersConfig, 2022, asset => asset.BurstId = Burst, minute: 1);
        Add("live video", OwnersConfig, 2023, asset =>
        {
            asset.MediaType = MediaType.Video;
            asset.IsLivePhotoVideo = true;
        });
        Add("live photo", OwnersConfig, 2023, asset =>
        {
            asset.MediaType = MediaType.LivePhoto;
            asset.PairedAssetId = IdOf("live video");
        });
        Add("noah's", othersConfig, 2020);
        Add("noah's undated", othersConfig, year: null);
        TraceId("burst", Burst);
        traces.Add(new Trace("failing", TraceKind.FileName, "mira-failing"));
    }

    public Guid Owner { get; } = Guid.NewGuid();
    public Guid Other { get; } = Guid.NewGuid();
    public Guid Admin { get; } = Guid.NewGuid();
    public Guid OwnersConfig { get; } = Guid.NewGuid();
    public Guid Burst { get; } = Guid.NewGuid();
    public Guid Purge { get; } = Guid.NewGuid();
    public Guid Crawl { get; } = Guid.NewGuid();
    public Guid Sweep { get; } = Guid.NewGuid();
    public MockFileSystem Files { get; } = new();

    public IReadOnlyList<Guid> AssetIds => [.. assets.Values.Select(asset => asset.Id)];

    public Guid IdOf(string name) => assets[name].Id;

    public string HashOf(string name) => assets[name].ContentHash;

    /// <summary>Every trace of an asset or burst that <paramref name="answer"/> holds.</summary>
    /// <param name="answer">An answer's headers and body.</param>
    public IReadOnlyList<Trace> TracesIn(string answer)
        => [.. traces.Where(trace => answer.Contains(trace.Text, StringComparison.OrdinalIgnoreCase))];

    /// <summary>Stores both libraries.</summary>
    /// <param name="connectionString">The database, as the runtime role.</param>
    /// <param name="ct">Cancels the writes.</param>
    public async Task SeedAsync(string connectionString, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        db.Users.AddRange(
            User(Owner, OwnerName),
            User(Other, "noah"),
            User(Admin, "ines", isAdmin: true));
        db.StorageConfigs.AddRange(
            new UserStorageConfig { Id = OwnersConfig, UserId = Owner, RootPath = "/data/originals/mira" },
            new UserStorageConfig { Id = othersConfig, UserId = Other, RootPath = "/data/originals/noah" });

        db.MediaAssets.AddRange(assets.Values);
        db.Bursts.Add(new Burst { Id = Burst, CreatedAt = seeded });

        db.Interactions.AddRange(
            new AssetInteraction { Id = Guid.NewGuid(), UserId = Owner, AssetId = IdOf("beach"), IsStarred = true },
            new AssetInteraction { Id = Guid.NewGuid(), UserId = Owner, AssetId = IdOf("hidden"), HiddenAt = seeded });
        db.SeenDays.Add(new SeenDay { UserId = Owner, Date = day, SeenAt = seeded });
        db.LibraryVisits.Add(new LibraryVisit { UserId = Owner, List = LibraryList.Undated, VisitedAt = seeded });
        db.BurstChecks.Add(new BurstCheck { AssetId = IdOf("burst cover"), CheckedAt = seeded, IsCandidate = true });
        db.IngestionFailures.Add(new IngestionFailure
        {
            StorageConfigId = OwnersConfig,
            FilePath = "2020/mira-failing.jpg",
            Fingerprint = "1",
            Failures = 1,
            Reason = "mira-failing.jpg is truncated",
        });
        db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = Owner,
            TokenHash = "hash",
            CreatedAt = seeded,
            ExpiresAt = seeded + Duration.FromDays(10_000),
        });
        AddWork(db.WorkItems);
        db.WorkerPresences.Add(new WorkerPresence { Name = "mira@nas", UserId = Owner, LastSeenAt = seeded, ExpiresAt = seeded });
        await db.SaveChangesAsync(ct);

        db.ProxyOrphans.Add(new ProxyOrphan
        {
            Id = Guid.NewGuid(),
            SweepId = Sweep,
            ProxyPath = ProxyPathOf(assets["beach"], ProxyType.WebVideo),
            StorageConfigId = OwnersConfig,
            SizeBytes = 1,
            LastWriteTime = seeded,
        });
        await db.SaveChangesAsync(ct);
        await db.Bursts.Where(burst => burst.Id == Burst)
            .ExecuteUpdateAsync(set => set.SetProperty(burst => burst.PrimaryAssetId, IdOf("burst cover")), ct);
        await new EfWorkScheduleIntervalRepository(db).InsertMissingAsync(ct);
    }

    /// <summary>Every row that is Mira's or about Mira's library, as text, but the sign-ins anyone may fail in Mira's name.</summary>
    /// <param name="connectionString">The database, as the runtime role.</param>
    /// <param name="ct">Cancels the read.</param>
    public async Task<IReadOnlyList<string>> OwnersRowsAsync(string connectionString, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        return await db.Database.SqlQuery<string>($"""
            WITH configs AS (SELECT "Id" FROM "StorageConfigs" WHERE "UserId" = {Owner}),
                 assets AS (SELECT "Id", "BurstId" FROM "MediaAssets" WHERE "StorageConfigId" IN (SELECT "Id" FROM configs))
            SELECT 'Users ' || to_jsonb(r)::text AS "Value" FROM "Users" r WHERE "Id" = {Owner}
            UNION ALL SELECT 'StorageConfigs ' || to_jsonb(r)::text FROM "StorageConfigs" r WHERE "UserId" = {Owner}
            UNION ALL SELECT 'MediaAssets ' || to_jsonb(r)::text FROM "MediaAssets" r WHERE "Id" IN (SELECT "Id" FROM assets)
            UNION ALL SELECT 'Metadata ' || to_jsonb(r)::text FROM "Metadata" r WHERE "AssetId" IN (SELECT "Id" FROM assets)
            UNION ALL SELECT 'ProxyFiles ' || to_jsonb(r)::text FROM "ProxyFiles" r WHERE "AssetId" IN (SELECT "Id" FROM assets)
            UNION ALL SELECT 'Bursts ' || to_jsonb(r)::text FROM "Bursts" r WHERE "Id" IN (SELECT "BurstId" FROM assets)
            UNION ALL SELECT 'BurstChecks ' || to_jsonb(r)::text FROM "BurstChecks" r WHERE "AssetId" IN (SELECT "Id" FROM assets)
            UNION ALL SELECT 'Interactions ' || to_jsonb(r)::text FROM "Interactions" r
                WHERE "UserId" = {Owner} OR "AssetId" IN (SELECT "Id" FROM assets)
            UNION ALL SELECT 'SeenDays ' || to_jsonb(r)::text FROM "SeenDays" r WHERE "UserId" = {Owner}
            UNION ALL SELECT 'LibraryVisits ' || to_jsonb(r)::text FROM "LibraryVisits" r WHERE "UserId" = {Owner}
            UNION ALL SELECT 'IngestionFailures ' || to_jsonb(r)::text FROM "IngestionFailures" r
                WHERE "StorageConfigId" IN (SELECT "Id" FROM configs)
            UNION ALL SELECT 'WorkItems ' || to_jsonb(r)::text FROM "WorkItems" r
                WHERE "RequestedBy" = {Owner} OR "StorageConfigId" IN (SELECT "Id" FROM configs)
            UNION ALL SELECT 'ProxyOrphans ' || to_jsonb(r)::text FROM "ProxyOrphans" r
                WHERE "StorageConfigId" IN (SELECT "Id" FROM configs)
            UNION ALL SELECT 'WorkerPresences ' || to_jsonb(r)::text FROM "WorkerPresences" r WHERE "UserId" = {Owner}
            UNION ALL SELECT 'RefreshTokens ' || to_jsonb(r)::text FROM "RefreshTokens" r WHERE "UserId" = {Owner}
            ORDER BY 1
            """).ToListAsync(ct);
    }

    private static User User(Guid id, string name, bool isAdmin = false)
        => TestUsers.New(
            id: id, username: name, email: $"{name}@example.com", passwordHash: Convert.ToBase64String(new byte[48]), isAdmin: isAdmin);

    private void Add(string name, Guid config, int? year, Action<MediaAsset>? change = null, int minute = 0)
    {
        var file = $"original-{name.Replace("'", string.Empty, StringComparison.Ordinal).Replace(' ', '-')}.jpg";
        var asset = new MediaAsset
        {
            Id = Guid.NewGuid(),
            StorageConfigId = config,
            FilePath = $"2020/{file}",
            FileName = file,
            ContentHash = Guid.NewGuid().ToString("N")[..16],
            MediaType = MediaType.Image,
            Captured = year is { } taken ? Recorded.At(new LocalDateTime(taken, day.Month, day.Day, 12, minute)) : null,
            LastSeenInStorage = seeded,
            FileModifiedAt = seeded,
            ArrivedAt = seeded,
            Metadata = new Metadata { Description = MediaDescription.Unknown, Blurhash = $"blur-{Guid.NewGuid():N}" },
        };
        change?.Invoke(asset);
        assets.Add(name, asset);

        foreach (var type in ProxyTypesOf(asset))
        {
            var path = ProxyPathOf(asset, type);
            asset.ProxyFiles.Add(new ProxyFile { Id = Guid.NewGuid(), ProxyPath = path, ProxyType = type, SizeBytes = 1, CreatedAt = seeded });
            Files.AddFile($"{StoragePath.ProxiesRoot}/{path}", new MockFileData($"{type} of {asset.ContentHash}"));
        }

        TraceId(name, asset.Id);
        traces.Add(new Trace(name, TraceKind.FileName, file));
        traces.Add(new Trace(name, TraceKind.Hash, asset.ContentHash));
        traces.Add(new Trace(name, TraceKind.Blurhash, asset.Metadata.Blurhash));
    }

    private void TraceId(string name, Guid id)
    {
        traces.Add(new Trace(name, TraceKind.Id, id.ToString("D")));
        traces.Add(new Trace(name, TraceKind.Id, id.ToString("N")));
    }

    private static ProxyType[] ProxyTypesOf(MediaAsset asset)
        => asset.MediaType == MediaType.Video ? [ProxyType.WebVideo] : [ProxyType.Thumbnail, ProxyType.FullPreview];

    private static string ProxyPathOf(MediaAsset asset, ProxyType type)
        => $"{new TwoLevelHexShardStrategy().GetDirectory(asset.StorageConfigId, asset.ContentHash)}/{type}";

    private void AddWork(DbSet<WorkItem> items)
        => items.AddRange(
            new WorkItem
            {
                Id = Purge,
                Kind = WorkKind.AssetPurge,
                Payload = WorkJson.Serialize(new AssetPurgePayload(OwnersConfig, [IdOf("removed")])),
                StorageConfigId = OwnersConfig,
                RequestedBy = Owner,
                RequestedAt = seeded,
                Status = WorkItemStatus.Succeeded,
                FinishedAt = seeded,
                UpdatedAt = seeded,
                Result = WorkJson.SerializeResult(new AssetPurgeResult(0, 1, 0, 0, 0, 0)),
            },
            new WorkItem
            {
                Id = Crawl,
                Kind = WorkKind.Crawl,
                Payload = WorkJson.Serialize(CrawlPayload.For(OwnersConfig)),
                StorageConfigId = OwnersConfig,
                RequestedAt = seeded,
                Status = WorkItemStatus.Queued,
                UpdatedAt = seeded,
            },
            new WorkItem
            {
                Id = Sweep,
                Kind = WorkKind.ProxySweep,
                Payload = WorkJson.Serialize(new ProxySweepPayload()),
                RequestedBy = Admin,
                RequestedAt = seeded,
                Status = WorkItemStatus.Succeeded,
                FinishedAt = seeded,
                UpdatedAt = seeded,
                Result = WorkJson.SerializeResult(new ProxySweepResult(1, 1, 0, 0)),
            });
}
