using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;
using NodaTime;
using System.Text.RegularExpressions;

namespace Anichron.Core.Tests.Unit.Data.Repository;

public sealed partial class AssetViewReaderTests
{
    private sealed class Everything(AssetSet set = AssetSet.Shown) : IAssetSelection
    {
        public AssetSet Set => set;

        public IQueryable<MediaAsset> Apply(IQueryable<MediaAsset> assets) => assets;
    }

    private sealed class OnlyAsset(Guid id) : IAssetSelection
    {
        public AssetSet Set => AssetSet.Shown;

        public IQueryable<MediaAsset> Apply(IQueryable<MediaAsset> assets) => assets.Where(a => a.Id == id);
    }

    private static async Task<IReadOnlyList<AssetView>> ReadAsync(AssetLibrary library, User caller, IAssetSelection? selection = null)
    {
        var options = await library.SeedAsync();
        await using var db = new AnichronDbContext(options);
        return await new EfAssetViewReader(db)
            .ReadAsync(caller.Id, selection ?? new Everything(), TestContext.Current.CancellationToken);
    }

    // ==========================================================================
    // Visibility (#241) and the hidden rule (#48)
    // ==========================================================================

    [Fact]
    public async Task ReadAsync_ReturnsOnlyTheCallersVisibleAssets()
    {
        var library = new AssetLibrary();
        var own = library.Asset(library.MiraConfig);
        library.Asset(library.MiraConfig, softDeleted: true);
        library.Asset(library.MiraArchive);
        library.Asset(library.AliceConfig);

        var views = await ReadAsync(library, library.Mira);

        views.Select(v => v.Id).Should().Equal(own.Id);
    }

    [Fact]
    public async Task ReadAsync_AssetTheCallerHid_IsExcluded()
    {
        var library = new AssetLibrary();
        var hidden = library.Asset(library.MiraConfig);
        var kept = library.Asset(library.MiraConfig);
        library.Interaction(library.Mira, hidden, hidden: true);

        var views = await ReadAsync(library, library.Mira);

        views.Select(v => v.Id).Should().Equal(kept.Id);
    }

    [Fact]
    public async Task ReadAsync_AssetAnotherUserHid_IsStillReturned()
    {
        var library = new AssetLibrary();
        var asset = library.Asset(library.MiraConfig);
        library.Interaction(library.Alice, asset, hidden: true);

        var views = await ReadAsync(library, library.Mira);

        views.Select(v => v.Id).Should().Equal(asset.Id);
    }

    [Fact]
    public async Task ReadAsync_AppliesTheSelectionAfterVisibility()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig);
        var wanted = library.Asset(library.MiraConfig);
        var alices = library.Asset(library.AliceConfig);

        (await ReadAsync(library, library.Mira, new OnlyAsset(wanted.Id))).Select(v => v.Id).Should().Equal(wanted.Id);
        (await ReadAsync(library, library.Mira, new OnlyAsset(alices.Id))).Should().BeEmpty();
    }

    // ==========================================================================
    // Interaction state
    // ==========================================================================

    [Fact]
    public async Task ReadAsync_NoInteractionRow_IsNeitherStarredNorLiked()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig);

        var view = (await ReadAsync(library, library.Mira)).Should().ContainSingle().Which;

        view.IsStarred.Should().BeFalse();
        view.IsLiked.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ReadAsync_CallersInteraction_IsReported(bool starred, bool liked)
    {
        var library = new AssetLibrary();
        var asset = library.Asset(library.MiraConfig);
        library.Interaction(library.Mira, asset, starred: starred, liked: liked);

        var view = (await ReadAsync(library, library.Mira)).Should().ContainSingle().Which;

        view.IsStarred.Should().Be(starred);
        view.IsLiked.Should().Be(liked);
    }

    [Fact]
    public async Task ReadAsync_AnotherUsersStarAndLike_AreNotShown()
    {
        var library = new AssetLibrary();
        var asset = library.Asset(library.MiraConfig);
        library.Interaction(library.Alice, asset, starred: true, liked: true);

        var view = (await ReadAsync(library, library.Mira)).Should().ContainSingle().Which;

        view.IsStarred.Should().BeFalse();
        view.IsLiked.Should().BeFalse();
    }

    // ==========================================================================
    // Asset fields
    // ==========================================================================

    [Fact]
    public async Task ReadAsync_MapsTheAssetMetadataAndProxies()
    {
        var library = new AssetLibrary();
        var asset = library.Asset(
            library.MiraConfig,
            new LocalDateTime(2019, 7, 14, 9, 30),
            MediaType.Video,
            false,
            new Metadata { Description = MediaDescription.Unknown with { Width = 4032, Height = 3024, Orientation = 6, DurationInSeconds = 12 }, Blurhash = "LEHV6nWB2yk8" },
            null,
            ProxyType.Thumbnail,
            ProxyType.WebVideo);
        asset.FileModifiedAt = Instant.FromUtc(2022, 10, 30, 21, 45);

        var view = (await ReadAsync(library, library.Mira)).Should().ContainSingle().Which;

        view.Should().Be(new AssetView(
            new AssetMedia(
                asset.Id, asset.ContentHash, MediaType.Video, 4032, 3024, 6, 12, "LEHV6nWB2yk8",
                HasThumbnail: true, HasPreview: false, HasCompactPreview: false, HasVideo: true,
                PairedMovId: null, PairedMovContentHash: null, PairedMovHasVideo: false),
            2019, 7, 14, new LocalDateTime(2019, 7, 14, 9, 30),
            IsStarred: false, IsLiked: false, BurstId: null, HiddenAt: null,
            ModifiedAt: Instant.FromUtc(2022, 10, 30, 21, 45)));
    }

    [Fact]
    public async Task ReadAsync_RowThatTookNewContent_KeepsItsIdAndReportsTheNewHash()
    {
        var library = new AssetLibrary();
        var asset = library.Asset(library.MiraConfig, proxyTypes: ProxyType.Thumbnail);
        asset.ContentHash = "0ld0ld0ld0ld0ld0";
        var options = await library.SeedAsync();
        await using (var db = new AnichronDbContext(options))
        {
            var row = await db.MediaAssets.Include(a => a.ProxyFiles).SingleAsync(TestContext.Current.CancellationToken);
            row.ContentHash = "n3wn3wn3wn3wn3wn";
            row.ProxyFiles.Single().ProxyPath = "n3/n3wn3wn3wn3wn3wn/thumbnail.jpg";
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var reading = new AnichronDbContext(options);
        var views = await new EfAssetViewReader(reading)
            .ReadAsync(library.Mira.Id, new Everything(), TestContext.Current.CancellationToken);

        var view = views.Should().ContainSingle().Which;
        (view.Id, view.Media.ContentHash).Should().Be((asset.Id, "n3wn3wn3wn3wn3wn"));
    }

    [Fact]
    public async Task ReadAsync_PreviewProxy_IsReported()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig, null, MediaType.Image, false, null, proxyTypes: ProxyType.FullPreview);

        var view = (await ReadAsync(library, library.Mira)).Should().ContainSingle().Which;

        (view.Media.HasThumbnail, view.Media.HasPreview, view.Media.HasCompactPreview, view.Media.HasVideo).Should().Be((false, true, false, false));
    }

    [Fact]
    public async Task ReadAsync_CompactPreviewProxy_IsReported()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig, null, MediaType.Image, false, null, proxyTypes: ProxyType.CompactPreview);

        var view = (await ReadAsync(library, library.Mira)).Should().ContainSingle().Which;

        (view.Media.HasThumbnail, view.Media.HasPreview, view.Media.HasCompactPreview, view.Media.HasVideo).Should().Be((false, false, true, false));
    }

    [Fact]
    public async Task ReadAsync_NoProxies_ReportsNone()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig);

        var view = (await ReadAsync(library, library.Mira)).Should().ContainSingle().Which;

        (view.Media.HasThumbnail, view.Media.HasPreview, view.Media.HasCompactPreview, view.Media.HasVideo).Should().Be((false, false, false, false));
    }

    [Fact]
    public async Task ReadAsync_NoMetadata_MapsToNulls()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig);

        var view = (await ReadAsync(library, library.Mira)).Should().ContainSingle().Which;

        view.Media.Width.Should().BeNull();
        view.Media.Height.Should().BeNull();
        view.Media.Orientation.Should().BeNull();
        view.Media.DurationInSeconds.Should().BeNull();
        view.Media.Blurhash.Should().BeNull();
    }

    [Fact]
    public async Task ReadAsync_BurstMember_ReportsItsBurst()
    {
        var library = new AssetLibrary();
        var member = library.Asset(library.MiraConfig);
        var burst = library.Burst(member, library.Asset(library.MiraConfig));

        var views = await ReadAsync(library, library.Mira, new OnlyAsset(member.Id));

        views.Should().ContainSingle().Which.BurstId.Should().Be(burst.Id);
    }

    [Fact]
    public async Task ReadAsync_OutsideABurst_ReportsNoBurst()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig);

        var view = (await ReadAsync(library, library.Mira)).Should().ContainSingle().Which;

        view.BurstId.Should().BeNull();
    }

    // ==========================================================================
    // Live Photo pairing
    // ==========================================================================

    private const string MovHash = "cafebabecafebabe";

    private static async Task<AssetView> LivePhotoAsync(bool movSoftDeleted, params ProxyType[] movProxies)
    {
        var library = new AssetLibrary();
        var mov = library.Asset(library.MiraConfig, type: MediaType.Video, softDeleted: movSoftDeleted, proxyTypes: movProxies);
        mov.ContentHash = MovHash;
        var heic = library.LivePhoto(mov);

        var views = await ReadAsync(library, library.Mira, new OnlyAsset(heic.Id));
        return views.Should().ContainSingle().Which;
    }

    [Fact]
    public async Task ReadAsync_PairedMovWithVideo_ReportsItsIdHashAndVideo()
    {
        var view = await LivePhotoAsync(movSoftDeleted: false, ProxyType.WebVideo);

        view.Media.PairedMovId.Should().NotBeNull();
        view.Media.PairedMovContentHash.Should().Be(MovHash);
        view.Media.PairedMovHasVideo.Should().BeTrue();
    }

    [Fact]
    public async Task ReadAsync_PairedMovWithoutVideo_ReportsItsIdButNoVideo()
    {
        var view = await LivePhotoAsync(movSoftDeleted: false, ProxyType.Thumbnail);

        view.Media.PairedMovId.Should().NotBeNull();
        view.Media.PairedMovHasVideo.Should().BeFalse();
    }

    [Fact]
    public async Task ReadAsync_SoftDeletedPairedMov_IsNotReported()
    {
        var view = await LivePhotoAsync(movSoftDeleted: true, ProxyType.WebVideo);

        view.Media.PairedMovId.Should().BeNull();
        view.Media.PairedMovContentHash.Should().BeNull();
        view.Media.PairedMovHasVideo.Should().BeFalse();
    }

    [Fact]
    public async Task ReadAsync_PairedMov_IsNotListedOnItsOwn()
    {
        var library = new AssetLibrary();
        var mov = library.Asset(library.MiraConfig, type: MediaType.Video, proxyTypes: ProxyType.WebVideo);
        var heic = library.LivePhoto(mov);
        var video = library.Asset(library.MiraConfig, type: MediaType.Video);

        var views = await ReadAsync(library, library.Mira);

        views.Select(v => v.Id).Should().BeEquivalentTo([heic.Id, video.Id]);
        views.Single(v => v.Id == heic.Id).Media.PairedMovId.Should().Be(mov.Id);
    }

    [Fact]
    public async Task ReadAsync_MovOfAHiddenLivePhoto_IsNotListedOnItsOwn()
    {
        var library = new AssetLibrary();
        var mov = library.Asset(library.MiraConfig, type: MediaType.Video);
        var heic = library.LivePhoto(mov);
        library.Interaction(library.Mira, heic, hidden: true);
        var kept = library.Asset(library.MiraConfig);

        var views = await ReadAsync(library, library.Mira);

        views.Select(v => v.Id).Should().Equal(kept.Id);
    }

    [Fact]
    public async Task ReadAsync_MovOfASoftDeletedLivePhoto_IsListedAsAVideo()
    {
        var library = new AssetLibrary();
        var mov = library.Asset(library.MiraConfig, type: MediaType.Video);
        library.LivePhoto(mov, softDeleted: true);

        var views = await ReadAsync(library, library.Mira);

        views.Select(v => v.Id).Should().Equal(mov.Id);
    }

    // ==========================================================================
    // BurstMembers (#299)
    // ==========================================================================

    [Fact]
    public async Task BurstMembers_ReturnsTheBurstsVisibleMembersOnly()
    {
        var library = new AssetLibrary();
        var first = library.Asset(library.MiraConfig);
        var second = library.Asset(library.MiraConfig);
        var hidden = library.Asset(library.MiraConfig);
        var deleted = library.Asset(library.MiraConfig, softDeleted: true);
        var burst = library.Burst(first, second, hidden, deleted);
        library.Interaction(library.Mira, hidden, hidden: true);
        library.Burst(library.Asset(library.MiraConfig), library.Asset(library.MiraConfig));
        library.Asset(library.MiraConfig);

        var views = await ReadAsync(library, library.Mira, new BurstMembers(burst.Id));

        views.Select(v => v.Id).Should().BeEquivalentTo([first.Id, second.Id]);
    }

    [Fact]
    public async Task BurstMembers_PairedMovInTheBurst_IsNotListed()
    {
        var library = new AssetLibrary();
        var mov = library.Asset(library.MiraConfig, type: MediaType.Video);
        var heic = library.LivePhoto(mov);
        var other = library.Asset(library.MiraConfig);
        var burst = library.Burst(heic, other, mov);

        var views = await ReadAsync(library, library.Mira, new BurstMembers(burst.Id));

        views.Select(v => v.Id).Should().BeEquivalentTo([heic.Id, other.Id]);
    }

    [Fact]
    public async Task BurstMembers_UnknownBurst_IsEmpty()
    {
        var library = new AssetLibrary();
        library.Burst(library.Asset(library.MiraConfig), library.Asset(library.MiraConfig));

        (await ReadAsync(library, library.Mira, new BurstMembers(Guid.NewGuid()))).Should().BeEmpty();
    }

    [Fact]
    public async Task BurstMembers_AnotherUsersBurst_IsEmpty()
    {
        var library = new AssetLibrary();
        var burst = library.Burst(library.Asset(library.AliceConfig), library.Asset(library.AliceConfig));

        (await ReadAsync(library, library.Mira, new BurstMembers(burst.Id))).Should().BeEmpty();
    }

    // ==========================================================================
    // Undated assets (#940)
    // ==========================================================================

    private static MediaAsset UndatedAsset(AssetLibrary library)
    {
        var asset = library.Asset(library.MiraConfig);
        asset.Captured = null;
        return asset;
    }

    [Fact]
    public async Task ReadAsync_UndatedAsset_IsLeftOutByDefault()
    {
        var library = new AssetLibrary();
        var dated = library.Asset(library.MiraConfig);
        UndatedAsset(library);

        (await ReadAsync(library, library.Mira)).Select(v => v.Id).Should().Equal(dated.Id);
    }

    [Fact]
    public async Task AssetsById_UndatedAsset_IsLeftOut()
    {
        var library = new AssetLibrary();
        var dated = library.Asset(library.MiraConfig);
        var undated = UndatedAsset(library);

        var views = await ReadAsync(library, library.Mira, new AssetsById([dated.Id, undated.Id]));

        views.Select(v => v.Id).Should().Equal(dated.Id);
    }

    [Fact]
    public async Task BurstMembers_UndatedMember_IsLeftOut()
    {
        var library = new AssetLibrary();
        var dated = library.Asset(library.MiraConfig);
        var burst = library.Burst(dated, UndatedAsset(library));

        var views = await ReadAsync(library, library.Mira, new BurstMembers(burst.Id));

        views.Select(v => v.Id).Should().Equal(dated.Id);
    }

    [Fact]
    public async Task HiddenAssets_UndatedAsset_IsListedWithoutACaptureDate()
    {
        var library = new AssetLibrary();
        var undated = UndatedAsset(library);
        library.Interaction(library.Mira, undated, hiddenAt: Monday);

        var view = (await ReadAsync(library, library.Mira, new HiddenAssets(After: null, Take: 10))).Should().ContainSingle().Which;

        (view.Id, view.Year, view.Month, view.Day, view.DateCaptured).Should().Be((undated.Id, null, null, null, null));
    }

    [Fact]
    public async Task HiddenAssets_UndatedAsset_IsOrderedAmongDatedOnesByWhenItWasHidden()
    {
        var library = new AssetLibrary();
        var older = library.Asset(library.MiraConfig);
        var undated = UndatedAsset(library);
        var newest = library.Asset(library.MiraConfig);
        library.Interaction(library.Mira, older, hiddenAt: Monday);
        library.Interaction(library.Mira, undated, hiddenAt: Monday + Duration.FromDays(1));
        library.Interaction(library.Mira, newest, hiddenAt: Monday + Duration.FromDays(2));

        var page = await HiddenPageAsync(library, after: null, size: 10);

        page.Items.Select(v => v.Id).Should().Equal(newest.Id, undated.Id, older.Id);
        page.Total.Should().Be(3);
    }

    // ==========================================================================
    // HiddenAssets (#558) through the keyset page
    // ==========================================================================

    private static readonly Instant Monday = Instant.FromUtc(2026, 11, 16, 9, 0);

    private static Guid Id(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");

    private static Task<AssetPage> HiddenPageAsync(EfAssetViewReader reader, Guid userId, KeysetCursor? after, int size)
        => reader.ReadPageAsync(
            userId, take => new HiddenAssets(after, take), size, TestContext.Current.CancellationToken);

    private static async Task<AssetPage> HiddenPageAsync(AssetLibrary library, KeysetCursor? after, int size)
    {
        var options = await library.SeedAsync();
        await using var db = new AnichronDbContext(options);
        return await HiddenPageAsync(new EfAssetViewReader(db), library.Mira.Id, after, size);
    }

    private static async Task<List<AssetView>> AllPagesAsync(AssetLibrary library, User caller, int size)
    {
        var options = await library.SeedAsync();
        await using var db = new AnichronDbContext(options);
        var reader = new EfAssetViewReader(db);
        var all = new List<AssetView>();
        KeysetCursor? after = null;
        for (var pages = 0; pages < 10; pages++)
        {
            var page = await HiddenPageAsync(reader, caller.Id, after, size);
            all.AddRange(page.Items);
            if (page.Next is not { } next)
                return all;
            after = next;
        }

        throw new InvalidOperationException("The pages never ended.");
    }

    [Fact]
    public async Task ReadPageAsync_FitsOnOnePage_HasNoNextCursor()
    {
        var library = new AssetLibrary();
        foreach (var day in Enumerable.Range(0, 2))
            library.Interaction(library.Mira, library.Asset(library.MiraConfig), hiddenAt: Monday + Duration.FromDays(day));

        var page = await HiddenPageAsync(library, after: null, size: 2);

        page.Items.Should().HaveCount(2);
        page.Next.Should().BeNull();
    }

    [Fact]
    public async Task ReadPageAsync_MoreThanAPage_TakesThePageSizeAndPointsAtItsLastRow()
    {
        var library = new AssetLibrary();
        foreach (var n in Enumerable.Range(1, 3))
        {
            var asset = library.Asset(library.MiraConfig);
            asset.Id = Id(n);
            library.Interaction(library.Mira, asset, hiddenAt: Monday + Duration.FromDays(n));
        }

        var page = await HiddenPageAsync(library, after: null, size: 2);

        page.Items.Select(v => v.Id).Should().Equal(Id(3), Id(2));
        page.Next.Should().Be(new KeysetCursor(Monday + Duration.FromDays(2), Id(2)));
    }

    [Fact]
    public async Task ReadPageAsync_AfterACursor_StartsWithTheNextRowInOrder()
    {
        var library = new AssetLibrary();
        foreach (var n in Enumerable.Range(1, 3))
        {
            var asset = library.Asset(library.MiraConfig);
            asset.Id = Id(n);
            library.Interaction(library.Mira, asset, hiddenAt: Monday + Duration.FromDays(n));
        }

        var page = await HiddenPageAsync(library, new KeysetCursor(Monday + Duration.FromDays(2), Id(2)), size: 2);

        page.Items.Select(v => v.Id).Should().Equal(Id(1));
        page.Next.Should().BeNull();
    }

    [Fact]
    public async Task ReadPageAsync_Total_CountsTheWholeListWhateverTheCursorAndPageSize()
    {
        var library = new AssetLibrary();
        foreach (var n in Enumerable.Range(1, 3))
        {
            var asset = library.Asset(library.MiraConfig);
            asset.Id = Id(n);
            library.Interaction(library.Mira, asset, hiddenAt: Monday + Duration.FromDays(n));
        }

        var page = await HiddenPageAsync(library, new KeysetCursor(Monday + Duration.FromDays(2), Id(2)), size: 1);

        page.Items.Select(v => v.Id).Should().Equal(Id(1));
        page.Total.Should().Be(3);
    }

    [Fact]
    public async Task CountAsync_CountsTheCallersListedAssetsInTheSelectionsSet()
    {
        var library = new AssetLibrary();
        library.Interaction(library.Mira, library.Asset(library.MiraConfig), hidden: true);
        library.Interaction(library.Mira, library.Asset(library.MiraConfig), hidden: true);
        library.Asset(library.MiraConfig);
        library.Interaction(library.Mira, library.Asset(library.MiraConfig, softDeleted: true), hidden: true);
        library.Interaction(library.Alice, library.Asset(library.AliceConfig), hidden: true);
        var mov = library.Asset(library.MiraConfig, type: MediaType.Video);
        library.Interaction(library.Mira, library.LivePhoto(mov), hidden: true);
        library.Interaction(library.Mira, mov, hidden: true);

        (await CountAsync(library, new Everything(AssetSet.Hidden))).Should().Be(3);
        (await CountAsync(library, new Everything(AssetSet.Shown))).Should().Be(1);
    }

    [Fact]
    public async Task CountAsync_CountsOnlyWhatTheSelectionAppliesTo()
    {
        var library = new AssetLibrary();
        var wanted = library.Asset(library.MiraConfig);
        library.Asset(library.MiraConfig);

        (await CountAsync(library, new OnlyAsset(wanted.Id))).Should().Be(1);
    }

    [Fact]
    public async Task CountAsync_IgnoresTheSelectionsPage()
    {
        var library = new AssetLibrary();
        foreach (var n in Enumerable.Range(1, 3))
            library.Interaction(library.Mira, library.Asset(library.MiraConfig, id: Id(n)), hiddenAt: Monday);

        (await CountAsync(library, new HiddenAssets(new KeysetCursor(Monday, Id(2)), Take: 1))).Should().Be(3);
    }

    [Fact]
    public async Task CountAsync_CountsUndatedAssetsOnlyForASelectionThatListsThem()
    {
        var library = new AssetLibrary();
        library.Interaction(library.Mira, library.Asset(library.MiraConfig), hidden: true);
        library.Interaction(library.Mira, UndatedAsset(library), hidden: true);

        (await CountAsync(library, new HiddenAssets(After: null, Take: 1))).Should().Be(2);
        (await CountAsync(library, new Everything(AssetSet.Hidden))).Should().Be(1);
    }

    private static async Task<int> CountAsync(AssetLibrary library, IAssetSelection selection)
    {
        var options = await library.SeedAsync();
        await using var db = new AnichronDbContext(options);
        return await new EfAssetViewReader(db).CountAsync(library.Mira.Id, selection, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AnyAsync_SomeOfTheCallersAssetsSelected_IsTrue()
    {
        var library = new AssetLibrary();
        var wanted = library.Asset(library.MiraConfig);
        library.Asset(library.MiraConfig);

        (await AnyAsync(library, new OnlyAsset(wanted.Id))).Should().BeTrue();
    }

    [Fact]
    public async Task AnyAsync_NothingSelected_IsFalse()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig);
        var alices = library.Asset(library.AliceConfig);

        (await AnyAsync(library, new OnlyAsset(alices.Id))).Should().BeFalse();
        (await AnyAsync(library, new Everything(AssetSet.Hidden))).Should().BeFalse();
    }

    private static async Task<bool> AnyAsync(AssetLibrary library, IAssetSelection selection)
    {
        var options = await library.SeedAsync();
        await using var db = new AnichronDbContext(options);
        return await new EfAssetViewReader(db).AnyAsync(library.Mira.Id, selection, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Query_UndatedArrivals_SelectsUndatedArrivalsAfterTheVisitInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfAssetViewReader.Query(db, Guid.NewGuid(), new UndatedArrivals(Monday)).ToQueryString();

        sql.Should().Contain("\"DateCaptured\" IS NULL")
            .And.MatchRegex(@"\.""ArrivedAt"" > @")
            .And.NotContain("\"DateCaptured\" IS NOT NULL");
    }

    [Fact]
    public async Task HiddenAssets_ReturnsTheCallersHiddenAssetsNewestHiddenFirstWithWhenTheyWereHidden()
    {
        var library = new AssetLibrary();
        var older = library.Asset(library.MiraConfig);
        var newest = library.Asset(library.MiraConfig);
        var middle = library.Asset(library.MiraConfig);
        library.Asset(library.MiraConfig);
        library.Interaction(library.Mira, older, hiddenAt: Monday);
        library.Interaction(library.Mira, newest, hiddenAt: Monday + Duration.FromDays(2));
        library.Interaction(library.Mira, middle, starred: true, hiddenAt: Monday + Duration.FromDays(1));

        var views = await ReadAsync(library, library.Mira, new HiddenAssets(After: null, Take: 10));

        views.Select(v => (v.Id, v.HiddenAt)).Should().Equal(
            (newest.Id, Monday + Duration.FromDays(2)),
            (middle.Id, Monday + Duration.FromDays(1)),
            (older.Id, Monday));
        views[1].IsStarred.Should().BeTrue();
    }

    [Fact]
    public async Task HiddenAssets_SameHiddenTime_IsOrderedByIdDescending()
    {
        var library = new AssetLibrary();
        var first = library.Asset(library.MiraConfig);
        first.Id = Id(1);
        var second = library.Asset(library.MiraConfig);
        second.Id = Id(2);
        library.Interaction(library.Mira, first, hiddenAt: Monday);
        library.Interaction(library.Mira, second, hiddenAt: Monday);

        var views = await ReadAsync(library, library.Mira, new HiddenAssets(After: null, Take: 10));

        views.Select(v => v.Id).Should().Equal(Id(2), Id(1));
    }

    [Fact]
    public async Task HiddenAssets_TakesAtMostThePageSize()
    {
        var library = new AssetLibrary();
        foreach (var day in Enumerable.Range(0, 3))
            library.Interaction(library.Mira, library.Asset(library.MiraConfig), hiddenAt: Monday + Duration.FromDays(day));

        var views = await ReadAsync(library, library.Mira, new HiddenAssets(After: null, Take: 2));

        views.Select(v => v.HiddenAt).Should().Equal(Monday + Duration.FromDays(2), Monday + Duration.FromDays(1));
    }

    [Fact]
    public async Task HiddenAssets_AfterACursor_StartsWithTheNextRowInOrder()
    {
        var library = new AssetLibrary();
        foreach (var n in Enumerable.Range(1, 4))
        {
            var asset = library.Asset(library.MiraConfig);
            asset.Id = Id(n);
            library.Interaction(library.Mira, asset, hiddenAt: n == 4 ? Monday - Duration.FromHours(1) : Monday);
        }

        var views = await ReadAsync(library, library.Mira, new HiddenAssets(new KeysetCursor(Monday, Id(2)), Take: 10));

        views.Select(v => v.Id).Should().Equal(Id(1), Id(4));
    }

    [Fact]
    public async Task HiddenAssets_KeysetPages_CoverTheSetWithoutGapsOrRepeats()
    {
        var library = new AssetLibrary();
        int[] hoursAfterMonday = [0, 0, 2, 2, 2, 1, 1];
        foreach (var (n, hours) in hoursAfterMonday.Select((hours, index) => (index + 1, hours)))
        {
            var asset = library.Asset(library.MiraConfig);
            asset.Id = Id(n);
            library.Interaction(library.Mira, asset, hiddenAt: Monday + Duration.FromHours(hours));
        }

        var all = await AllPagesAsync(library, library.Mira, size: 2);

        all.Select(v => v.Id).Should().Equal(Id(5), Id(4), Id(3), Id(7), Id(6), Id(2), Id(1));
    }

    [Fact]
    public async Task HiddenAssets_LeavesOutWhatIsNotTheCallersVisibleHiddenAsset()
    {
        var library = new AssetLibrary();
        var hidden = library.Asset(library.MiraConfig);
        library.Interaction(library.Mira, hidden, hidden: true);
        library.Asset(library.MiraConfig);
        library.Interaction(library.Mira, library.Asset(library.MiraConfig), starred: true);
        library.Interaction(library.Alice, library.Asset(library.MiraConfig), hidden: true);
        library.Interaction(library.Alice, library.Asset(library.AliceConfig), hidden: true);
        library.Interaction(library.Mira, library.Asset(library.MiraArchive), hidden: true);
        library.Interaction(library.Mira, library.Asset(library.MiraConfig, softDeleted: true), hidden: true);

        var views = await ReadAsync(library, library.Mira, new HiddenAssets(After: null, Take: 10));

        views.Select(v => v.Id).Should().Equal(hidden.Id);
    }

    [Fact]
    public async Task HiddenAssets_HiddenLivePhoto_IsListedWithoutItsPairedMov()
    {
        var library = new AssetLibrary();
        var mov = library.Asset(library.MiraConfig, type: MediaType.Video);
        var heic = library.LivePhoto(mov);
        library.Interaction(library.Mira, heic, hidden: true);
        library.Interaction(library.Mira, mov, hidden: true);

        var views = await ReadAsync(library, library.Mira, new HiddenAssets(After: null, Take: 10));

        var view = views.Should().ContainSingle().Which;
        (view.Id, view.Media.PairedMovId).Should().Be((heic.Id, mov.Id));
    }

    [Fact]
    public async Task ReadAsync_ShownSet_ReportsNoHiddenTime()
    {
        var library = new AssetLibrary();
        library.Interaction(library.Mira, library.Asset(library.MiraConfig), starred: true);

        var views = await ReadAsync(library, library.Mira);

        views.Should().ContainSingle().Which.HiddenAt.Should().BeNull();
    }

    // ==========================================================================
    // UndatedAssets (#941)
    // ==========================================================================

    private static MediaAsset Undated(AssetLibrary library, Instant modifiedAt, int? id = null, UserStorageConfig? config = null)
    {
        var asset = library.Asset(config ?? library.MiraConfig, id: id is { } n ? Id(n) : null);
        asset.Captured = null;
        asset.FileModifiedAt = modifiedAt;
        return asset;
    }

    private static async Task<AssetPage> UndatedPageAsync(AssetLibrary library, KeysetCursor? after, int size)
    {
        var options = await library.SeedAsync();
        await using var db = new AnichronDbContext(options);
        return await new EfAssetViewReader(db).ReadPageAsync(
            library.Mira.Id, take => new UndatedAssets(after, take), size, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UndatedAssets_ListsOnlyUndatedAssetsNewestModifiedFirstWithTheirModifiedTime()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig).FileModifiedAt = Monday + Duration.FromDays(9);
        var older = Undated(library, Monday);
        var newest = Undated(library, Monday + Duration.FromDays(2));
        var middle = Undated(library, Monday + Duration.FromDays(1));

        var views = await ReadAsync(library, library.Mira, new UndatedAssets(After: null, Take: 10));

        views.Select(v => (v.Id, v.ModifiedAt, v.DateCaptured)).Should().Equal(
            (newest.Id, Monday + Duration.FromDays(2), null),
            (middle.Id, Monday + Duration.FromDays(1), null),
            (older.Id, Monday, null));
    }

    [Fact]
    public async Task UndatedAssets_SameModifiedTime_IsOrderedByIdDescending()
    {
        var library = new AssetLibrary();
        Undated(library, Monday, id: 1);
        Undated(library, Monday, id: 2);

        var views = await ReadAsync(library, library.Mira, new UndatedAssets(After: null, Take: 10));

        views.Select(v => v.Id).Should().Equal(Id(2), Id(1));
    }

    [Fact]
    public async Task UndatedAssets_AfterACursor_StartsWithTheNextRowInOrder()
    {
        var library = new AssetLibrary();
        foreach (var n in Enumerable.Range(1, 3))
            Undated(library, Monday, id: n);
        Undated(library, Monday - Duration.FromHours(1), id: 4);

        var page = await UndatedPageAsync(library, new KeysetCursor(Monday, Id(2)), size: 10);

        page.Items.Select(v => v.Id).Should().Equal(Id(1), Id(4));
        page.Total.Should().Be(4);
    }

    [Fact]
    public async Task UndatedAssets_MoreThanAPage_PointsAtTheModifiedTimeAndIdOfItsLastRow()
    {
        var library = new AssetLibrary();
        Undated(library, Monday + Duration.FromDays(1), id: 1);
        Undated(library, Monday, id: 2);
        library.Asset(library.MiraConfig);

        var page = await UndatedPageAsync(library, after: null, size: 1);

        page.Items.Select(v => v.Id).Should().Equal(Id(1));
        page.Next.Should().Be(new KeysetCursor(Monday + Duration.FromDays(1), Id(1)));
        page.Total.Should().Be(2);
    }

    [Fact]
    public async Task UndatedAssets_LeavesOutWhatIsNotTheCallersShownVisibleAsset()
    {
        var library = new AssetLibrary();
        var shown = Undated(library, Monday);
        library.Interaction(library.Mira, Undated(library, Monday), hidden: true);
        library.Interaction(library.Alice, shown, hidden: true);
        Undated(library, Monday, config: library.AliceConfig);
        Undated(library, Monday, config: library.MiraArchive);
        Undated(library, Monday).IsSoftDeleted = true;

        var views = await ReadAsync(library, library.Mira, new UndatedAssets(After: null, Take: 10));

        views.Select(v => v.Id).Should().Equal(shown.Id);
    }

    [Fact]
    public async Task UndatedAssets_UndatedLivePhoto_IsListedOnceWithItsVideo()
    {
        var library = new AssetLibrary();
        var mov = Undated(library, Monday);
        mov.MediaType = MediaType.Video;
        var heic = library.LivePhoto(mov);
        heic.Captured = null;
        heic.FileModifiedAt = Monday;

        var views = await ReadAsync(library, library.Mira, new UndatedAssets(After: null, Take: 10));

        var view = views.Should().ContainSingle().Which;
        (view.Id, view.Media.PairedMovId).Should().Be((heic.Id, mov.Id));
    }

    [Fact]
    public void Query_UndatedAssets_PagesUndatedAssetsByModifiedTimeAndIdInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfAssetViewReader.Query(db, Guid.NewGuid(), new UndatedAssets(new KeysetCursor(Monday, Id(1)), 61)).ToQueryString();

        sql.Should().MatchRegex(@"\.""FileModifiedAt"" < @cursor_At OR \(\w+\.""FileModifiedAt"" = @cursor_At AND \w+\.""Id"" < @cursor_Id\)")
            .And.MatchRegex(@"ORDER BY \w+\.""FileModifiedAt"" DESC, \w+\.""Id"" DESC\s+LIMIT @p")
            .And.MatchRegex(@"ORDER BY \w+\.""FileModifiedAt"" DESC, \w+\.""Id"" DESC$")
            .And.Contain("\"DateCaptured\" IS NULL")
            .And.NotContain("\"DateCaptured\" IS NOT NULL");
    }

    // ==========================================================================
    // Generated SQL
    // ==========================================================================

    [Fact]
    public void Query_HiddenAssets_PagesByKeysetInSqlAndKeepsTheOrderOutermost()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfAssetViewReader.Query(db, Guid.NewGuid(), new HiddenAssets(new KeysetCursor(Monday, Id(1)), 61)).ToQueryString();

        sql.Should().MatchRegex(@"\.""HiddenAt"" < @cursor_At OR \(\w+\.""HiddenAt"" = @cursor_At AND \w+\.""Id"" < @cursor_Id\)")
            .And.MatchRegex(@"ORDER BY \w+\.""HiddenAt"" DESC, \w+\.""Id"" DESC\s+LIMIT @p")
            .And.MatchRegex(@"ORDER BY \w+\.""HiddenAt"" DESC, \w+\.""Id"" DESC$", "the joins around the page must not lose its order")
            .And.Contain("\"HiddenAt\" IS NOT NULL")
            .And.NotContain(";");
    }

    [Fact]
    public void Query_DatedSelection_FiltersOutUndatedAssetsInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfAssetViewReader.Query(db, Guid.NewGuid(), new Everything()).ToQueryString();

        sql.Should().Contain("\"DateCaptured\" IS NOT NULL");
    }

    [Fact]
    public void Query_HiddenAssets_KeepsUndatedAssets()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfAssetViewReader.Query(db, Guid.NewGuid(), new HiddenAssets(After: null, 61)).ToQueryString();

        sql.Should().NotContain("\"DateCaptured\" IS NOT NULL");
    }

    [Fact]
    public void Query_HiddenAssets_FirstPageHasNoKeyset()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfAssetViewReader.Query(db, Guid.NewGuid(), new HiddenAssets(After: null, 61)).ToQueryString();

        sql.Should().NotContain("@cursor").And.Contain("LIMIT @p");
    }

    [Fact]
    public void Query_BurstMembers_FiltersOnTheBurstAfterVisibility()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfAssetViewReader.Query(db, Guid.NewGuid(), new BurstMembers(Guid.NewGuid())).ToQueryString();

        sql.Should().Contain("\"BurstId\" = @BurstId")
            .And.Contain("\"IsDisabled\"")
            .And.Contain("\"HiddenAt\" IS NOT NULL")
            .And.NotContain(";");
    }

    [Fact]
    public void Query_BurstMembers_ExcludesPairedMovsInTheSameStatement()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfAssetViewReader.Query(db, Guid.NewGuid(), new BurstMembers(Guid.NewGuid())).ToQueryString();

        PairedMovExclusions(sql).Should().Be(1);
        sql.Should().NotContain(";");
    }

    private static int PairedMovExclusions(string sql) => PairedMovExclusion().Count(sql);

    [GeneratedRegex(@"""PairedAssetId"" = \w+\.""Id""\)")]
    private static partial Regex PairedMovExclusion();

    [Fact]
    public void Query_FiltersVisibilityTheHiddenRuleAndTheInteractionJoinOnTheCaller()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = EfAssetViewReader.Query(db, Guid.NewGuid(), new Everything()).ToQueryString();

        sql.Should().Contain("JOIN \"StorageConfigs\"")
            .And.Contain("\"IsDisabled\"")
            .And.Contain("\"IsSoftDeleted\"")
            .And.Contain("\"HiddenAt\" IS NOT NULL")
            .And.Contain("LEFT JOIN")
            .And.Contain("FROM \"Interactions\"");
        sql.Split("\"UserId\" = @").Should().HaveCount(5,
            "the owned-config check, the hidden rule, the paired-MOV exclusion and the interaction join each filter on the caller");
    }

    [Fact]
    public async Task ReadAsync_IsNotTracked()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig);
        var options = await library.SeedAsync();
        await using var db = new AnichronDbContext(options);

        await new EfAssetViewReader(db).ReadAsync(library.Mira.Id, new Everything(), TestContext.Current.CancellationToken);

        db.ChangeTracker.Entries().Should().BeEmpty();
    }
}
