using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Testing.Domain;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Data.Repository;

public sealed class BurstRepositoryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly LocalDateTime Noon = new(2024, 7, 15, 12, 0, 0);

    private static object[] Photo(
        string name, Guid config, int seconds, string? make = "Apple", string? model = "iPhone 15 Pro",
        bool? candidate = true, bool softDeleted = false, Guid? id = null, ProxyType[]? proxies = null, bool? videoDeleted = null)
    {
        var assetId = id ?? Guid.NewGuid();
        var video = videoDeleted is { } deleted ? Video(config, name, deleted) : null;
        var asset = new MediaAsset
        {
            Id = assetId,
            StorageConfigId = config,
            FilePath = name,
            FileName = name,
            ContentHash = name,
            Captured = Recorded.At(Noon.PlusSeconds(seconds)),
            IsSoftDeleted = softDeleted,
            Metadata = new Metadata { AssetId = assetId, Description = MediaDescription.Unknown with { CameraMake = make, CameraModel = model } },
            ProxyFiles = [.. (proxies ?? [ProxyType.Thumbnail]).Select(type => new ProxyFile { Id = Guid.NewGuid(), AssetId = assetId, ProxyType = type, ProxyPath = $"{name}/{type}" })],
            PairedAsset = video,
        };
        return candidate is { } isCandidate ? [asset, new BurstCheck { AssetId = assetId, IsCandidate = isCandidate }] : [asset];
    }

    private static MediaAsset Video(Guid config, string photo, bool softDeleted) => new()
    {
        Id = Guid.NewGuid(),
        StorageConfigId = config,
        FilePath = $"{photo}.mov",
        FileName = $"{photo}.mov",
        ContentHash = $"{photo}.mov",
        MediaType = MediaType.Video,
        IsLivePhotoVideo = true,
        IsSoftDeleted = softDeleted,
    };

    [Fact]
    public async Task GetCandidatesNearAsync_ReturnsTheConfigsCheckedCandidatesOfThatCameraInsideTheWindowOldestFirstAsync()
    {
        var name = Guid.NewGuid().ToString();
        var (config, other) = (Guid.NewGuid(), Guid.NewGuid());
        var (low, high) = (Guid.Parse("00000000-0000-0000-0000-000000000001"), Guid.Parse("00000000-0000-0000-0000-000000000002"));
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.AddRange((IEnumerable<object>)[
                .. Photo("at-start.jpg", config, -120),
                .. Photo("tie-high.jpg", config, 0, id: high),
                .. Photo("tie-low.jpg", config, 0, id: low),
                .. Photo("at-end.jpg", config, 120, proxies: [ProxyType.Thumbnail, ProxyType.FullPreview], videoDeleted: true),
                .. Photo("too-early.jpg", config, -121),
                .. Photo("too-late.jpg", config, 121),
                .. Photo("other-make.jpg", config, 0, make: "Canon"),
                .. Photo("other-model.jpg", config, 0, model: "iPhone 14"),
                .. Photo("other-config.jpg", other, 0),
                .. Photo("unchecked.jpg", config, 0, candidate: null),
                .. Photo("no-candidate.jpg", config, 0, candidate: false),
                .. Photo("deleted.jpg", config, 0, softDeleted: true),
                .. Photo("live.jpg", config, 0, videoDeleted: false),
                .. Photo("no-thumbnail.jpg", config, 0, proxies: [ProxyType.FullPreview])]);
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        var near = await new EfBurstRepository(db).GetCandidatesNearAsync(
            config, "Apple", "iPhone 15 Pro", Noon.PlusSeconds(-120), Noon.PlusSeconds(120), Ct);

        near.Select(a => a.FileName).Should().Equal("at-start.jpg", "tie-low.jpg", "tie-high.jpg", "at-end.jpg");
        near.Should().AllSatisfy(a => a.ProxyFiles.Should().Contain(p => p.ProxyType == ProxyType.Thumbnail));
    }

    [Fact]
    public async Task GetInConfigWithMembersAsync_LeavesOutBurstsWithoutMembersAsync()
    {
        var name = Guid.NewGuid().ToString();
        var config = Guid.NewGuid();
        var (withMember, memberless) = (Guid.NewGuid(), Guid.NewGuid());
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.Bursts.AddRange(new Burst { Id = withMember }, new Burst { Id = memberless });
            seed.MediaAssets.Add(new MediaAsset { Id = Guid.NewGuid(), StorageConfigId = config, BurstId = withMember, FilePath = "a.jpg", FileName = "a.jpg", ContentHash = "cafe" });
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        var loaded = await new EfBurstRepository(db).GetInConfigWithMembersAsync(config, Ct);

        loaded.Should().ContainSingle().Which.Id.Should().Be(withMember);
    }

    [Fact]
    public async Task RemoveCheckAsync_CheckedPhoto_DeletesItsRowAtTheNextSaveAsync()
    {
        var name = Guid.NewGuid().ToString();
        var asset = new MediaAsset { Id = Guid.NewGuid(), StorageConfigId = Guid.NewGuid(), FilePath = "a.jpg", FileName = "a.jpg", ContentHash = "cafe" };
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.MediaAssets.Add(asset);
            seed.BurstChecks.Add(new BurstCheck { AssetId = asset.Id, IsCandidate = true });
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        await new EfBurstRepository(db).RemoveCheckAsync(asset.Id, Ct);
        await db.SaveChangesAsync(Ct);

        (await db.BurstChecks.IgnoreQueryFilters().CountAsync(Ct)).Should().Be(0);
    }

    [Fact]
    public async Task RemoveCheckAsync_SoftDeletedPhoto_StillDeletesItsRowAsync()
    {
        var name = Guid.NewGuid().ToString();
        var asset = new MediaAsset { Id = Guid.NewGuid(), StorageConfigId = Guid.NewGuid(), FilePath = "a.jpg", FileName = "a.jpg", ContentHash = "cafe", IsSoftDeleted = true };
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.MediaAssets.Add(asset);
            seed.BurstChecks.Add(new BurstCheck { AssetId = asset.Id, IsCandidate = true });
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        await new EfBurstRepository(db).RemoveCheckAsync(asset.Id, Ct);
        await db.SaveChangesAsync(Ct);

        (await db.BurstChecks.IgnoreQueryFilters().CountAsync(Ct)).Should().Be(0);
    }

    [Fact]
    public async Task RemoveCheckAsync_UncheckedPhoto_ChangesNothingAsync()
    {
        await using var db = AnichronDbContexts.InMemory();

        await new EfBurstRepository(db).RemoveCheckAsync(Guid.NewGuid(), Ct);

        db.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Fact]
    public async Task GetUncheckedPhotosAsync_AfterAPhoto_ReturnsOnlyThoseThatComeAfterItAsync()
    {
        var name = Guid.NewGuid().ToString();
        var configId = Guid.NewGuid();
        var noon = new LocalDateTime(2024, 6, 1, 12, 0);
        var lowId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var highId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var earlier = UncheckedPhoto(configId, Guid.NewGuid(), noon.PlusMinutes(-1));
        var atCursor = UncheckedPhoto(configId, lowId, noon);
        var sameTimeLaterId = UncheckedPhoto(configId, highId, noon);
        var later = UncheckedPhoto(configId, Guid.NewGuid(), noon.PlusMinutes(1));
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.MediaAssets.AddRange(later, sameTimeLaterId, atCursor, earlier);
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        var photos = await new EfBurstRepository(db).GetUncheckedPhotosAsync(configId, atCursor, 10, Ct);

        photos.Select(p => p.Id).Should().Equal(highId, later.Id);
    }

    [Fact]
    public async Task GetUncheckedPhotosAsync_NoCursor_StartsAtTheOldestAsync()
    {
        var name = Guid.NewGuid().ToString();
        var configId = Guid.NewGuid();
        var noon = new LocalDateTime(2024, 6, 1, 12, 0);
        var older = UncheckedPhoto(configId, Guid.NewGuid(), noon);
        var newer = UncheckedPhoto(configId, Guid.NewGuid(), noon.PlusMinutes(1));
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.MediaAssets.AddRange(newer, older);
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        var photos = await new EfBurstRepository(db).GetUncheckedPhotosAsync(configId, null, 10, Ct);

        photos.Select(p => p.Id).Should().Equal(older.Id, newer.Id);
    }

    [Fact]
    public void GetUncheckedPhotosAsync_OnPostgres_ComparesCaptureTimeThenIdInTheQuery()
    {
        using var db = AnichronDbContexts.NpgsqlModel();
        var after = UncheckedPhoto(Guid.NewGuid(), Guid.NewGuid(), new LocalDateTime(2024, 6, 1, 12, 0));

        var sql = new EfBurstRepository(db).UncheckedPhotosAfter(after.StorageConfigId, after).ToQueryString();

        sql.Should().Contain("""m."DateCaptured" > @capturedAt""")
           .And.Contain("""m."DateCaptured" = @capturedAt AND m."Id" > @id""");
    }

    [Fact]
    public async Task GetUncheckedPhotosAsync_SoftDeletedPhoto_IsLeftOutAsync()
    {
        var name = Guid.NewGuid().ToString();
        var configId = Guid.NewGuid();
        var active = UncheckedPhoto(configId, Guid.NewGuid(), Noon);
        var trashed = UncheckedPhoto(configId, Guid.NewGuid(), Noon);
        trashed.IsSoftDeleted = true;
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.MediaAssets.AddRange(active, trashed);
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        var photos = await new EfBurstRepository(db).GetUncheckedPhotosAsync(configId, null, 10, Ct);

        photos.Should().ContainSingle().Which.Id.Should().Be(active.Id);
    }

    [Fact]
    public async Task UncheckedPhotos_UndatedOrDateOnlyPhoto_IsNeitherLoadedNorCountedAsync()
    {
        var name = Guid.NewGuid().ToString();
        var configId = Guid.NewGuid();
        var dated = UncheckedPhoto(configId, Guid.NewGuid(), Noon);
        var undated = UncheckedPhoto(configId, Guid.NewGuid(), Noon);
        undated.Captured = null;
        var dateOnly = UncheckedPhoto(configId, Guid.NewGuid(), Noon);
        dateOnly.Captured = new CaptureDate(Noon.Date.AtMidnight(), null, CaptureSource.RecordedDateOnly, null);
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.MediaAssets.AddRange(dated, undated, dateOnly);
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        var repository = new EfBurstRepository(db);

        (await repository.GetUncheckedPhotosAsync(configId, null, 10, Ct)).Should().ContainSingle().Which.Id.Should().Be(dated.Id);
        (await repository.CountUncheckedPhotosAsync(configId, Ct)).Should().Be(1);
    }

    [Fact]
    public async Task UncheckedPhotos_LivePhoto_IsNeitherLoadedNorCountedButOneWhoseVideoIsSoftDeletedIsAsync()
    {
        var name = Guid.NewGuid().ToString();
        var configId = Guid.NewGuid();
        var still = UncheckedPhoto(configId, Guid.NewGuid(), Noon);
        var live = UncheckedPhoto(configId, Guid.NewGuid(), Noon.PlusMinutes(1));
        live.MediaType = MediaType.LivePhoto;
        live.PairedAsset = Video(configId, "live", softDeleted: false);
        var videoDeleted = UncheckedPhoto(configId, Guid.NewGuid(), Noon.PlusMinutes(2));
        videoDeleted.MediaType = MediaType.LivePhoto;
        videoDeleted.PairedAsset = Video(configId, "video-deleted", softDeleted: true);
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.MediaAssets.AddRange(still, live, videoDeleted);
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        var repository = new EfBurstRepository(db);

        (await repository.GetUncheckedPhotosAsync(configId, null, 10, Ct)).Select(p => p.Id).Should().Equal(still.Id, videoDeleted.Id);
        (await repository.CountUncheckedPhotosAsync(configId, Ct)).Should().Be(2);
    }

    [Fact]
    public void UncheckedPhotos_StatesTheNotLivePhotosInItsOwnPredicate()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfBurstRepository(db).UncheckedPhotos(Guid.NewGuid()).ToQueryString();

        sql.Should().Contain("""LEFT JOIN "MediaAssets" AS m0 ON m."PairedAssetId" = m0.""")
           .And.Contain("""WHERE b."AssetId" = m."Id") AND (m."PairedAssetId" IS NULL OR m0."IsSoftDeleted")""");
    }

    [Fact]
    public void CandidatesLabelled_StatesTheNotLiveCandidatesInItsOwnPredicate()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfBurstRepository(db).CandidatesLabelled(Guid.NewGuid(), "burst-1").ToQueryString();

        sql.Should().Contain("""LEFT JOIN "MediaAssets" AS m0 ON m."PairedAssetId" = m0.""")
           .And.Contain("""AND NOT (m."IsSoftDeleted") AND (m."PairedAssetId" IS NULL OR m0."IsSoftDeleted")""");
    }

    [Fact]
    public void CandidatesNear_StatesTheNotLiveCandidatesInItsOwnPredicate()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfBurstRepository(db)
            .CandidatesNear(Guid.NewGuid(), "Apple", "iPhone 15 Pro", Noon, Noon.PlusSeconds(120))
            .ToQueryString();

        sql.Should().Contain("""LEFT JOIN "MediaAssets" AS m1 ON m."PairedAssetId" = m1.""")
           .And.Contain("""WHERE b."AssetId" = m."Id" AND b."IsCandidate") AND (m."PairedAssetId" IS NULL OR m1."IsSoftDeleted")""");
    }

    [Fact]
    public void UncheckedPhotos_StatesThePhotosWithARecordedTimeInItsOwnPredicate()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfBurstRepository(db).UncheckedPhotos(Guid.NewGuid()).ToQueryString();

        sql.Should().Contain("""m."MediaType" IN ('Image', 'LivePhoto') AND m."CaptureSource" IN ('Recorded', 'RecordedInUtc') AND NOT EXISTS""");
    }

    [Fact]
    public void UncheckedPhotos_StatesTheActivePhotosInItsOwnPredicate()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfBurstRepository(db).UncheckedPhotos(Guid.NewGuid()).ToQueryString();

        sql.Should().Contain("""WHERE m."StorageConfigId" = @storageConfigId AND NOT (m."IsSoftDeleted") AND m."MediaType" IN""");
    }

    [Fact]
    public async Task GetCandidatesLabelledAsync_ReturnsTheConfigsActiveCandidatesWithTheLabelAsync()
    {
        var name = Guid.NewGuid().ToString();
        var (config, other) = (Guid.NewGuid(), Guid.NewGuid());
        static object[] Labelled(
            string file, Guid inConfig, string label = "burst-1", bool candidate = true, bool softDeleted = false, bool? videoDeleted = null)
        {
            var rows = Photo(file, inConfig, 0, candidate: candidate, softDeleted: softDeleted, videoDeleted: videoDeleted);
            ((BurstCheck)rows[1]).CameraBurstId = label;
            return rows;
        }

        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.AddRange((IEnumerable<object>)[
                .. Labelled("wanted.jpg", config),
                .. Labelled("other-label.jpg", config, label: "burst-2"),
                .. Labelled("other-config.jpg", other),
                .. Labelled("no-candidate.jpg", config, candidate: false),
                .. Labelled("deleted.jpg", config, softDeleted: true),
                .. Labelled("live.jpg", config, videoDeleted: false),
                .. Labelled("video-deleted.jpg", config, videoDeleted: true)]);
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        var labelled = await new EfBurstRepository(db).GetCandidatesLabelledAsync(config, "burst-1", Ct);

        labelled.Select(a => a.FileName).Should().BeEquivalentTo("wanted.jpg", "video-deleted.jpg");
    }

    [Fact]
    public void CandidatesLabelled_StatesTheActiveCandidatesInItsOwnPredicate()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfBurstRepository(db).CandidatesLabelled(Guid.NewGuid(), "burst-1").ToQueryString();

        sql.Should().Contain("""AND m."StorageConfigId" = @storageConfigId AND NOT (m."IsSoftDeleted")""");
    }

    [Fact]
    public void CandidatesNear_StatesTheActiveCandidatesInItsOwnPredicate()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfBurstRepository(db)
            .CandidatesNear(Guid.NewGuid(), "Apple", "iPhone 15 Pro", Noon, Noon.PlusSeconds(120))
            .ToQueryString();

        sql.Should().Contain("""WHERE m."StorageConfigId" = @storageConfigId AND NOT (m."IsSoftDeleted") AND m."DateCaptured" >= @from""");
    }

    [Fact]
    public async Task GetUncheckedPhotosAsync_SameCaptureTime_ReturnsTheLowerIdFirstAsync()
    {
        var name = Guid.NewGuid().ToString();
        var configId = Guid.NewGuid();
        var noon = new LocalDateTime(2024, 6, 1, 12, 0);
        var lower = UncheckedPhoto(configId, Guid.Parse("00000000-0000-0000-0000-000000000001"), noon);
        var higher = UncheckedPhoto(configId, Guid.Parse("00000000-0000-0000-0000-000000000002"), noon);
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.MediaAssets.AddRange(higher, lower);
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        var photos = await new EfBurstRepository(db).GetUncheckedPhotosAsync(configId, null, 10, Ct);

        photos.Select(p => p.Id).Should().Equal(lower.Id, higher.Id);
    }

    [Fact]
    public async Task GetUncheckedPhotosAsync_CheckedPhoto_IsLeftOutAsync()
    {
        var name = Guid.NewGuid().ToString();
        var configId = Guid.NewGuid();
        var noon = new LocalDateTime(2024, 6, 1, 12, 0);
        var checkedPhoto = UncheckedPhoto(configId, Guid.NewGuid(), noon);
        var uncheckedPhoto = UncheckedPhoto(configId, Guid.NewGuid(), noon.PlusMinutes(1));
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.MediaAssets.AddRange(checkedPhoto, uncheckedPhoto);
            seed.BurstChecks.Add(new BurstCheck { AssetId = checkedPhoto.Id, IsCandidate = false });
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = AnichronDbContexts.InMemory(name);
        var photos = await new EfBurstRepository(db).GetUncheckedPhotosAsync(configId, null, 10, Ct);

        photos.Should().ContainSingle().Which.Id.Should().Be(uncheckedPhoto.Id);
    }

    private static MediaAsset UncheckedPhoto(Guid configId, Guid id, LocalDateTime capturedAt) => new()
    {
        Id = id,
        StorageConfigId = configId,
        FilePath = $"{id}.heic",
        FileName = $"{id}.heic",
        ContentHash = id.ToString("N"),
        MediaType = MediaType.Image,
        Captured = Recorded.At(capturedAt),
    };
}
