using Anichron.Core;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Worker.Files;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Tests.Integration.Ingestion;

public sealed class IngestionSaverTests(PostgresServer server)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly Guid Moved = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid AtPath = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid Other = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly Guid MovedVideo = Guid.Parse("d2d2d2d2-0000-0000-0000-000000000000");
    private static readonly Guid AtPathVideo = Guid.Parse("e2e2e2e2-0000-0000-0000-000000000000");

    private async Task<string> LibraryAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var (user, config) = (Guid.NewGuid(), Guid.NewGuid());
        MediaAsset Photo(Guid id, string path, string hash) => new()
        {
            Id = id,
            StorageConfigId = config,
            FilePath = path,
            FileName = path,
            ContentHash = hash,
            MediaType = MediaType.Image,
        };

        await using var db = PostgresServer.Context(connectionString);
        db.Users.Add(new User { SecurityStamp = Guid.Empty, Id = user, Username = "mira", Email = "mira@example.com", PasswordHash = "hash" });
        db.StorageConfigs.Add(new UserStorageConfig { Id = config, UserId = user, RootPath = "/data/originals/mira" });
        db.MediaAssets.AddRange(
            Photo(Moved, "2023/photo.jpg", "abc123"), Photo(AtPath, "2024/taken.jpg", "f00d"), Photo(Other, "2022/other.jpg", "beef"),
            Photo(MovedVideo, "2023/photo.mov", "cafebabe"), Photo(AtPathVideo, "2024/taken.mov", "0ldm0v"));
        await db.SaveChangesAsync(Ct);
        return connectionString;
    }

    private static async Task<Dictionary<Guid, (string Hash, SoftDeleteReason? Reason)>> RowsAsync(string connectionString)
    {
        await using var db = PostgresServer.Context(connectionString);
        return await db.MediaAssets.IgnoreQueryFilters().ToDictionaryAsync(a => a.Id, a => (a.ContentHash, a.SoftDeleteReason), Ct);
    }

    private static IngestionContext Taking(params (MediaAsset AtPath, MediaAsset Moved)[] halves) => new()
    {
        Classification = new(
            new FileClassification(FileOutcome.OverwrittenByMove, halves[0].AtPath, Retired: halves[0].Moved),
            halves.Length > 1 ? new FileClassification(FileOutcome.OverwrittenByMove, halves[1].AtPath, Retired: halves[1].Moved) : null,
            PairingAction.None),
        Item = new SingleFileItem("/data/originals/mira/2024/taken.jpg", "2024/taken.jpg", MediaType.Image),
        Config = new UserStorageConfig { Id = Guid.NewGuid(), RootPath = "/data/originals/mira" },
        AttemptId = Guid.NewGuid(),
        Space = new ProxySpace(() => new ProxyDiskSpace(long.MaxValue, 0)),
        Original = Substitute.For<OriginalFile>(),
    };

    private static async Task<bool> TakeContentAsync(string connectionString, string hash)
    {
        await using var db = PostgresServer.Context(connectionString);
        var moved = await db.MediaAssets.SingleAsync(a => a.Id == Moved, Ct);
        var atPath = await db.MediaAssets.SingleAsync(a => a.Id == AtPath, Ct);
        (moved.IsSoftDeleted, moved.SoftDeleteReason) = (true, SoftDeleteReason.Missing);
        atPath.ContentHash = hash;
        return await new IngestionSaver(db, new EfMediaAssetRepository(db), new Arrival(Substitute.For<IClock>())).TrySaveItemAsync(Taking((atPath, moved)), null, Ct);
    }

    private static async Task<bool> TakeLivePhotoAsync(string connectionString, string videoHash)
    {
        await using var db = PostgresServer.Context(connectionString);
        var rows = await db.MediaAssets.ToDictionaryAsync(a => a.Id, Ct);
        var (moved, atPath, movedVideo, atPathVideo) = (rows[Moved], rows[AtPath], rows[MovedVideo], rows[AtPathVideo]);
        (moved.IsSoftDeleted, moved.SoftDeleteReason) = (true, SoftDeleteReason.Missing);
        (movedVideo.IsSoftDeleted, movedVideo.SoftDeleteReason) = (true, SoftDeleteReason.Superseded);
        (atPath.ContentHash, atPathVideo.ContentHash) = ("abc123", videoHash);
        return await new IngestionSaver(db, new EfMediaAssetRepository(db), new Arrival(Substitute.For<IClock>()))
            .TrySaveItemAsync(Taking((atPath, moved), (atPathVideo, movedVideo)), null, Ct);
    }

    [Fact]
    public async Task TrySaveItemAsync_RetiringFirst_ThePathsRowTakesTheRetiredRowsContentAsync()
    {
        var connectionString = await LibraryAsync();

        var saved = await TakeContentAsync(connectionString, "abc123");

        saved.Should().BeTrue();
        (await RowsAsync(connectionString)).Should().BeEquivalentTo(new Dictionary<Guid, (string, SoftDeleteReason?)>
        {
            [Moved] = ("abc123", SoftDeleteReason.Missing),
            [AtPath] = ("abc123", null),
            [Other] = ("beef", null),
            [MovedVideo] = ("cafebabe", null),
            [AtPathVideo] = ("0ldm0v", null),
        });
    }

    [Fact]
    public async Task TrySaveItemAsync_RetiringFirst_ContentHeldByAnotherActiveRow_RollsBackTheSoftDeleteAsync()
    {
        var connectionString = await LibraryAsync();

        var saved = await TakeContentAsync(connectionString, "beef");

        saved.Should().BeFalse();
        (await RowsAsync(connectionString)).Should().BeEquivalentTo(new Dictionary<Guid, (string, SoftDeleteReason?)>
        {
            [Moved] = ("abc123", null),
            [AtPath] = ("f00d", null),
            [Other] = ("beef", null),
            [MovedVideo] = ("cafebabe", null),
            [AtPathVideo] = ("0ldm0v", null),
        });
    }

    [Fact]
    public async Task TrySaveItemAsync_RetiringFirst_BothHalvesOfALivePhoto_TakeTheRetiredRowsContentAsync()
    {
        var connectionString = await LibraryAsync();

        var saved = await TakeLivePhotoAsync(connectionString, "cafebabe");

        saved.Should().BeTrue();
        (await RowsAsync(connectionString)).Should().BeEquivalentTo(new Dictionary<Guid, (string, SoftDeleteReason?)>
        {
            [Moved] = ("abc123", SoftDeleteReason.Missing),
            [AtPath] = ("abc123", null),
            [Other] = ("beef", null),
            [MovedVideo] = ("cafebabe", SoftDeleteReason.Superseded),
            [AtPathVideo] = ("cafebabe", null),
        });
    }

    [Fact]
    public async Task TrySaveItemAsync_RetiringFirst_LivePhotoWhoseVideoLosesTheRace_RollsBackBothSoftDeletesAsync()
    {
        var connectionString = await LibraryAsync();

        var saved = await TakeLivePhotoAsync(connectionString, "beef");

        saved.Should().BeFalse();
        (await RowsAsync(connectionString)).Should().BeEquivalentTo(new Dictionary<Guid, (string, SoftDeleteReason?)>
        {
            [Moved] = ("abc123", null),
            [AtPath] = ("f00d", null),
            [Other] = ("beef", null),
            [MovedVideo] = ("cafebabe", null),
            [AtPathVideo] = ("0ldm0v", null),
        });
    }

    // ==========================================================================
    // A Live Photo moved onto a still photo hands its video over in the same save
    // ==========================================================================

    private static readonly Guid Video = Guid.Parse("b2b2b2b2-0000-0000-0000-000000000000");

    private async Task<string> LivePhotoAndStillPhotoAsync(Guid livePhoto, Guid stillPhoto)
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var (user, config) = (Guid.NewGuid(), Guid.NewGuid());
        MediaAsset Row(Guid id, string path, string hash, Guid? pairedAssetId = null) => new()
        {
            Id = id,
            StorageConfigId = config,
            FilePath = path,
            FileName = path,
            ContentHash = hash,
            MediaType = pairedAssetId is null ? MediaType.Image : MediaType.LivePhoto,
            PairedAssetId = pairedAssetId,
        };

        await using var db = PostgresServer.Context(connectionString);
        db.Users.Add(new User { SecurityStamp = Guid.Empty, Id = user, Username = "mira", Email = "mira@example.com", PasswordHash = "hash" });
        db.StorageConfigs.Add(new UserStorageConfig { Id = config, UserId = user, RootPath = "/data/originals/mira" });
        db.MediaAssets.AddRange(
            Row(Video, "B.mov", "b1b1"), Row(livePhoto, "B.heic", "b0b0", Video), Row(stillPhoto, "A.heic", "a0a0"));
        await db.SaveChangesAsync(Ct);
        return connectionString;
    }

    [Theory]
    [InlineData("11111111-0000-0000-0000-000000000000", "99999999-0000-0000-0000-000000000000")]
    [InlineData("99999999-0000-0000-0000-000000000000", "11111111-0000-0000-0000-000000000000")]
    public async Task TrySaveItemAsync_LivePhotoMovedOntoAStillPhoto_HandsTheVideoOverAfterRetiringFirstAsync(
        string livePhotoId, string stillPhotoId)
    {
        var (livePhoto, stillPhoto) = (Guid.Parse(livePhotoId), Guid.Parse(stillPhotoId));
        var connectionString = await LivePhotoAndStillPhotoAsync(livePhoto, stillPhoto);
        await using (var db = PostgresServer.Context(connectionString))
        {
            var rows = await db.MediaAssets.ToDictionaryAsync(a => a.Id, Ct);
            var (moved, atPath, video) = (rows[livePhoto], rows[stillPhoto], rows[Video]);
            var context = new IngestionContext
            {
                Classification = new(
                    new FileClassification(FileOutcome.OverwrittenByMove, atPath, Retired: moved),
                    new FileClassification(FileOutcome.Moved, video),
                    PairingAction.AttachMov),
                Item = new LivePhotoPairItem("/data/originals/mira/A.heic", "A.heic", "/data/originals/mira/A.mov", "A.mov"),
                Config = new UserStorageConfig { Id = atPath.StorageConfigId, RootPath = "/data/originals/mira" },
                AttemptId = Guid.NewGuid(),
                Space = new ProxySpace(() => new ProxyDiskSpace(long.MaxValue, 0)),
                Original = Substitute.For<OriginalFile>(),
            };
            var repository = new EfMediaAssetRepository(db);
            await new PairedMovResolver(
                    repository,
                    new StoredContent(
                        repository, Substitute.For<IBurstRepository>(), new SeenInStorage(Substitute.For<IClock>(), new MockFileSystem()),
                        NullLogger<StoredContent>.Instance),
                    new SeenInStorage(Substitute.For<IClock>(), new MockFileSystem()), Substitute.For<IGuidFactory>(),
                    NullLogger<PairedMovResolver>.Instance)
                .PairAsync(context, atPath, Ct);
            (moved.IsSoftDeleted, moved.SoftDeleteReason, atPath.ContentHash, video.FilePath) = (true, SoftDeleteReason.Missing, "b0b0", "A.mov");

            (await new IngestionSaver(db, repository, new Arrival(Substitute.For<IClock>())).TrySaveItemAsync(context, null, Ct)).Should().BeTrue();
        }

        await using var read = PostgresServer.Context(connectionString);
        (await read.MediaAssets.IgnoreQueryFilters().ToDictionaryAsync(a => a.Id, a => (a.PairedAssetId, a.IsSoftDeleted), Ct))
            .Should().BeEquivalentTo(new Dictionary<Guid, (Guid?, bool)>
            {
                [livePhoto] = (null, true),
                [stillPhoto] = (Video, false),
                [Video] = (null, false),
            });
    }
}
