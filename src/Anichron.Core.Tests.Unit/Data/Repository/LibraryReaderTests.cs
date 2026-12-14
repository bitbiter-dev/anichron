using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Data.Repository;

public sealed class LibraryReaderTests
{
    private static readonly Instant Visited = Instant.FromUtc(2026, 12, 10, 9, 0);
    private static readonly Instant Earlier = Visited - Duration.FromHours(1);
    private static readonly Instant Later = Visited + Duration.FromHours(1);

    private static async Task<Library> ReadAsync(AssetLibrary library, User caller)
    {
        await using var db = new AnichronDbContext(await library.SeedAsync());
        return await new EfLibraryReader(db, new EfAssetViewReader(db), new EfSoftDeletedAssetReader(db))
            .ReadAsync(caller.Id, TestContext.Current.CancellationToken);
    }

    private static MediaAsset Undated(AssetLibrary library, Instant arrivedAt, UserStorageConfig? config = null, Instant? modifiedAt = null)
    {
        var asset = library.Asset(config ?? library.MiraConfig);
        asset.Captured = null;
        asset.ArrivedAt = arrivedAt;
        asset.FileModifiedAt = modifiedAt ?? arrivedAt;
        return asset;
    }

    private static MediaAsset Removed(AssetLibrary library, Instant arrivedAt, UserStorageConfig? config = null, Instant? lastSeen = null)
    {
        var asset = library.Asset(config ?? library.MiraConfig, softDeleted: true);
        asset.SoftDeleteReason = SoftDeleteReason.Missing;
        asset.ArrivedAt = arrivedAt;
        asset.LastSeenInStorage = lastSeen ?? arrivedAt;
        return asset;
    }

    private static MediaAsset Hidden(AssetLibrary library, Instant hiddenAt, Instant? arrivedAt = null)
    {
        var asset = library.Asset(library.MiraConfig);
        asset.ArrivedAt = arrivedAt ?? Earlier;
        library.Interaction(library.Mira, asset, hiddenAt: hiddenAt);
        return asset;
    }

    // ==========================================================================
    // Totals and covers
    // ==========================================================================

    [Fact]
    public async Task ReadAsync_CountsEachOfTheCallersLists()
    {
        var library = new AssetLibrary();
        Hidden(library, Earlier);
        Hidden(library, Later);
        library.Interaction(library.Mira, Undated(library, Earlier), hiddenAt: Later);
        Removed(library, Earlier);
        Undated(library, Earlier);
        Undated(library, Earlier);
        library.Asset(library.MiraConfig);
        Removed(library, Earlier, library.AliceConfig);
        Undated(library, Earlier, library.AliceConfig);
        Removed(library, Earlier, library.MiraArchive);

        var read = await ReadAsync(library, library.Mira);

        (read.Hidden.Total, read.Removed.Total, read.Undated.Total).Should().Be((3, 1, 2));
    }

    [Fact]
    public async Task ReadAsync_CoversAreEachListsFirstThreeInItsOrder()
    {
        var library = new AssetLibrary();
        var hidden = Enumerable.Range(1, 4).Select(day => Hidden(library, Instant.FromUtc(2026, 12, day, 9, 0))).ToList();
        var removed = Enumerable.Range(1, 4).Select(day => Removed(library, Earlier, lastSeen: Instant.FromUtc(2026, 12, day, 9, 0))).ToList();
        var undated = Enumerable.Range(1, 4).Select(day => Undated(library, Earlier, modifiedAt: Instant.FromUtc(2026, 12, day, 9, 0))).ToList();

        var read = await ReadAsync(library, library.Mira);

        read.Hidden.Covers.Select(cover => cover.Id).Should().Equal(hidden[3].Id, hidden[2].Id, hidden[1].Id);
        read.Removed.Covers.Select(cover => cover.Id).Should().Equal(removed[3].Id, removed[2].Id, removed[1].Id);
        read.Undated.Covers.Select(cover => cover.Id).Should().Equal(undated[3].Id, undated[2].Id, undated[1].Id);
        (read.Hidden.Total, read.Removed.Total, read.Undated.Total).Should().Be((4, 4, 4));
    }

    [Fact]
    public async Task ReadAsync_EmptyLibrary_HasNoCoversAndNothingNew()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig);

        var read = await ReadAsync(library, library.Mira);

        read.Should().BeEquivalentTo(new Library(new Shelf(0, [], false), new Shelf(0, [], false), new Shelf(0, [], false)));
    }

    // ==========================================================================
    // New since the last visit
    // ==========================================================================

    [Fact]
    public async Task ReadAsync_ListsNeverVisited_CountEverythingAsNew()
    {
        var library = new AssetLibrary();
        Removed(library, Earlier);
        Undated(library, Earlier);

        var read = await ReadAsync(library, library.Mira);

        (read.Removed.New, read.Undated.New).Should().Be((true, true));
    }

    [Fact]
    public async Task ReadAsync_ArrivedAfterTheVisit_IsNew()
    {
        var library = new AssetLibrary();
        Removed(library, Earlier);
        Removed(library, Later);
        Undated(library, Earlier);
        Undated(library, Later);
        library.Visit(library.Mira, LibraryList.Removed, Visited);
        library.Visit(library.Mira, LibraryList.Undated, Visited);

        var read = await ReadAsync(library, library.Mira);

        (read.Removed.New, read.Undated.New).Should().Be((true, true));
    }

    [Fact]
    public async Task ReadAsync_ArrivedBeforeOrAtTheVisit_IsNotNew()
    {
        var library = new AssetLibrary();
        Removed(library, Earlier);
        Removed(library, Visited);
        Undated(library, Earlier);
        Undated(library, Visited);
        library.Visit(library.Mira, LibraryList.Removed, Visited);
        library.Visit(library.Mira, LibraryList.Undated, Visited);

        var read = await ReadAsync(library, library.Mira);

        (read.Removed.New, read.Undated.New).Should().Be((false, false));
    }

    [Fact]
    public async Task ReadAsync_EachListReadsItsOwnVisit()
    {
        var library = new AssetLibrary();
        Removed(library, Later);
        Undated(library, Later);
        library.Visit(library.Mira, LibraryList.Removed, Later);

        var read = await ReadAsync(library, library.Mira);

        (read.Removed.New, read.Undated.New).Should().Be((false, true));
    }

    [Fact]
    public async Task ReadAsync_UndatedVisitedLater_ReadsOnlyItsOwnVisit()
    {
        var library = new AssetLibrary();
        Removed(library, Later);
        Undated(library, Later);
        library.Visit(library.Mira, LibraryList.Undated, Later);

        var read = await ReadAsync(library, library.Mira);

        (read.Removed.New, read.Undated.New).Should().Be((true, false));
    }

    [Fact]
    public async Task ReadAsync_AnotherUsersVisit_LeavesTheCallersListsNew()
    {
        var library = new AssetLibrary();
        Removed(library, Earlier);
        Undated(library, Earlier);
        library.Visit(library.Alice, LibraryList.Removed, Later);
        library.Visit(library.Alice, LibraryList.Undated, Later);

        var read = await ReadAsync(library, library.Mira);

        (read.Removed.New, read.Undated.New).Should().Be((true, true));
    }

    [Fact]
    public async Task ReadAsync_ArrivalsTheCallerCannotSee_AreNotNew()
    {
        var library = new AssetLibrary();
        Removed(library, Later, library.AliceConfig);
        Undated(library, Later, library.AliceConfig);
        Removed(library, Later, library.MiraArchive);
        Undated(library, Later, library.MiraArchive);
        var dated = library.Asset(library.MiraConfig);
        dated.ArrivedAt = Later;
        library.Visit(library.Mira, LibraryList.Removed, Visited);
        library.Visit(library.Mira, LibraryList.Undated, Visited);

        var read = await ReadAsync(library, library.Mira);

        (read.Removed.New, read.Undated.New).Should().Be((false, false));
    }

    [Fact]
    public async Task ReadAsync_HiddenUndatedArrival_IsNotNewInUndated()
    {
        var library = new AssetLibrary();
        library.Interaction(library.Mira, Undated(library, Later), hiddenAt: Later);
        library.Visit(library.Mira, LibraryList.Undated, Visited);

        (await ReadAsync(library, library.Mira)).Undated.New.Should().BeFalse();
    }

    [Fact]
    public async Task ReadAsync_RemovedLivePhotosVideoArrivingAlone_IsNotNew()
    {
        var library = new AssetLibrary();
        var video = Removed(library, Later);
        Removed(library, Earlier).PairedAssetId = video.Id;
        library.Visit(library.Mira, LibraryList.Removed, Visited);

        var read = await ReadAsync(library, library.Mira);

        (read.Removed.Total, read.Removed.New).Should().Be((1, false));
    }

    [Fact]
    public async Task ReadAsync_HiddenArrival_IsNeverNew()
    {
        var library = new AssetLibrary();
        Hidden(library, Later, arrivedAt: Later);

        (await ReadAsync(library, library.Mira)).Hidden.New.Should().BeFalse();
    }
}
