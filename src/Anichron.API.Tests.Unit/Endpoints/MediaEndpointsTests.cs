using Anichron.API.Endpoints;
using Anichron.API.Tests.Unit.Infrastructure;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.Extensions.DependencyInjection;
using NodaTime.Serialization.SystemTextJson;
using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class MediaEndpointsTests
{
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid AssetId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly JsonSerializerOptions NodaTimeJson =
        new JsonSerializerOptions(JsonSerializerDefaults.Web).ConfigureForNodaTime(DateTimeZoneProviders.Tzdb);

    private sealed class TestFixture
    {
        public IAssetInteractionWriter Interactions { get; } = Substitute.For<IAssetInteractionWriter>();
        public IAssetViewReader Reader { get; } = Substitute.For<IAssetViewReader>();
        public ISoftDeletedAssetReader SoftDeleted { get; } = Substitute.For<ISoftDeletedAssetReader>();
        public IWorkQueue Queue { get; } = Substitute.For<IWorkQueue>();

        public TestFixture()
        {
            Reader.ReadAsync(Arg.Any<Guid>(), Arg.Any<IAssetSelection>(), Arg.Any<CancellationToken>()).Returns([]);
            SoftDeleted.ReadPageAsync(Arg.Any<Guid>(), Arg.Any<KeysetCursor?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(new SoftDeletedPage([], null, 0));
        }

        public Task<AuthenticatedTestApp> StartAsync()
            => AuthenticatedTestApp.StartAsync(api => api.MapMediaEndpoints(), services =>
            {
                services.AddSingleton(Interactions);
                services.AddSingleton(Reader);
                services.AddSingleton(SoftDeleted);
                services.AddSingleton(Queue);
            });
    }

    // ==========================================================================
    // PATCH interaction (#46)
    // ==========================================================================

    private static HttpRequestMessage Patch(object body, Guid? userId = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/assets/{AssetId}/interaction")
        {
            Content = JsonContent.Create(body),
        };
        if (userId is { } caller)
            request.Headers.Add(AuthenticatedTestApp.UserHeader, caller.ToString());
        return request;
    }

    [Fact]
    public async Task PatchInteraction_OwnAsset_PassesThePresentFlagsAndReturnsTheResultingStateAsync()
    {
        var fixture = new TestFixture();
        fixture.Interactions.ApplyAsync(UserId, AssetId, new InteractionChange(null, true, null), Arg.Any<CancellationToken>())
            .Returns(new InteractionState(Starred: true, Liked: true, Hidden: false));
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(Patch(new { liked = true }, UserId), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<AssetInteractionDto>(TestContext.Current.CancellationToken))
            .Should().Be(new AssetInteractionDto(Starred: true, Liked: true, Hidden: false, DisplayWeight: 2.0));
    }

    [Fact]
    public async Task PatchInteraction_EveryFlag_IsPassedAsSentAsync()
    {
        var fixture = new TestFixture();
        fixture.Interactions.ApplyAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<InteractionChange>(), Arg.Any<CancellationToken>())
            .Returns(new InteractionState(false, false, false));
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(
            Patch(new { starred = true, liked = false, hidden = true }, UserId), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await fixture.Interactions.Received(1).ApplyAsync(
            UserId, AssetId, new InteractionChange(true, false, true), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PatchInteraction_EmptyBody_PassesNoChangeAsync()
    {
        var fixture = new TestFixture();
        fixture.Interactions.ApplyAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<InteractionChange>(), Arg.Any<CancellationToken>())
            .Returns(new InteractionState(false, false, false));
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(Patch(new { }, UserId), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<AssetInteractionDto>(TestContext.Current.CancellationToken))
            .Should().Be(new AssetInteractionDto(false, false, false, 1.0));
        await fixture.Interactions.Received(1).ApplyAsync(
            UserId, AssetId, new InteractionChange(null, null, null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PatchInteraction_NoBodyAtAll_PassesNoChangeAsync()
    {
        var fixture = new TestFixture();
        fixture.Interactions.ApplyAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<InteractionChange>(), Arg.Any<CancellationToken>())
            .Returns(new InteractionState(false, true, false));
        await using var app = await fixture.StartAsync();
        using var client = app.Client;
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/assets/{AssetId}/interaction");
        request.Headers.Add(AuthenticatedTestApp.UserHeader, UserId.ToString());

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<AssetInteractionDto>(TestContext.Current.CancellationToken))
            .Should().Be(new AssetInteractionDto(false, true, false, 2.0));
        await fixture.Interactions.Received(1).ApplyAsync(
            UserId, AssetId, new InteractionChange(null, null, null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PatchInteraction_BodyNamingAnotherUser_WritesForTheCallerAsync()
    {
        var fixture = new TestFixture();
        fixture.Interactions.ApplyAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<InteractionChange>(), Arg.Any<CancellationToken>())
            .Returns(new InteractionState(true, false, false));
        await using var app = await fixture.StartAsync();
        using var client = app.Client;
        var other = Guid.Parse("cccccccc-0000-0000-0000-000000000003");

        using var response = await client.SendAsync(
            Patch(new { userId = other, starred = true }, UserId), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await fixture.Interactions.Received(1).ApplyAsync(
            UserId, AssetId, new InteractionChange(true, null, null), Arg.Any<CancellationToken>());
        await fixture.Interactions.DidNotReceive().ApplyAsync(
            other, Arg.Any<Guid>(), Arg.Any<InteractionChange>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PatchInteraction_NotVisibleToTheCaller_ReturnsNotFoundAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(Patch(new { starred = true }, UserId), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PatchInteraction_Anonymous_ReturnsUnauthorizedWithoutAWriteAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(Patch(new { starred = true }), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await fixture.Interactions.DidNotReceive().ApplyAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<InteractionChange>(), Arg.Any<CancellationToken>());
    }

    // ==========================================================================
    // GET hidden (#558)
    // ==========================================================================

    private static readonly Instant HiddenOn = Instant.FromUtc(2026, 11, 20, 8, 15, 30) + Duration.FromTicks(1234560);

    private static HttpRequestMessage GetHidden(string query = "")
        => AuthenticatedTestApp.Get($"/api/v1/assets/hidden{query}", UserId);

    private static AssetView Hidden(int n, Instant? hiddenAt = null)
    {
        var view = AssetViews.Image(Guid.Parse($"00000000-0000-0000-0000-{n:D12}"), new LocalDateTime(2019, 11, 12, 9, 0));
        return view with { HiddenAt = hiddenAt ?? (HiddenOn - Duration.FromMinutes(n)) };
    }

    private static AssetView[] HiddenViews(int count) => [.. Enumerable.Range(1, count).Select(n => Hidden(n))];

    private static async Task<HiddenAssetsPageDto> ReadPageAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<HiddenAssetsPageDto>(NodaTimeJson, TestContext.Current.CancellationToken);
        page.Should().NotBeNull();
        return page;
    }

    [Fact]
    public async Task GetHidden_WithoutACursor_ReadsTheCallersFirstPageAndOneMoreAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(GetHidden(), TestContext.Current.CancellationToken);

        var page = await ReadPageAsync(response);
        page.Items.Should().BeEmpty();
        page.Next.Should().BeNull();
        await fixture.Reader.Received(1).ReadAsync(
            UserId, new HiddenAssets(After: null, Take: 61), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetHidden_ReturnsEachAssetAloneWithWhenItWasHiddenAsync()
    {
        var fixture = new TestFixture();
        var view = Hidden(1, HiddenOn) with { BurstId = Guid.NewGuid(), IsStarred = true };
        fixture.Reader.ReadAsync(Arg.Any<Guid>(), Arg.Any<IAssetSelection>(), Arg.Any<CancellationToken>()).Returns([view]);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(GetHidden(), TestContext.Current.CancellationToken);

        var item = (await ReadPageAsync(response)).Items.Should().ContainSingle().Which;
        item.HiddenAt.Should().Be(HiddenOn);
        item.Asset.Id.Should().Be(view.Id);
        (item.Asset.Year, item.Asset.Month, item.Asset.Day).Should().Be((2019, 11, 12));
        item.Asset.Burst.Should().BeNull("a hidden frame is shown alone");
        item.Asset.Interaction.Should().Be(new AssetInteractionDto(Starred: true, Liked: false, Hidden: true, DisplayWeight: 1.0));
    }

    [Fact]
    public async Task GetHidden_UndatedAsset_HasNoYearMonthOrDayAsync()
    {
        var fixture = new TestFixture();
        var view = Hidden(1, HiddenOn) with { Year = null, Month = null, Day = null, DateCaptured = null };
        fixture.Reader.ReadAsync(Arg.Any<Guid>(), Arg.Any<IAssetSelection>(), Arg.Any<CancellationToken>()).Returns([view]);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(GetHidden(), TestContext.Current.CancellationToken);

        var asset = (await ReadPageAsync(response)).Items.Should().ContainSingle().Which.Asset;
        (asset.Id, asset.Year, asset.Month, asset.Day).Should().Be((view.Id, null, null, null));
    }

    [Fact]
    public async Task GetHidden_ReturnsTheCallersHiddenTotalAsync()
    {
        var fixture = new TestFixture();
        fixture.Reader.CountAsync(UserId, new HiddenAssets(null, 60), Arg.Any<CancellationToken>()).Returns(1234);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(GetHidden(), TestContext.Current.CancellationToken);

        (await ReadPageAsync(response)).Total.Should().Be(1234);
    }

    [Fact]
    public async Task GetHidden_FullPage_IsTheFirstSixtyWithNoNextAsync()
    {
        var fixture = new TestFixture();
        fixture.Reader.ReadAsync(Arg.Any<Guid>(), Arg.Any<IAssetSelection>(), Arg.Any<CancellationToken>()).Returns(HiddenViews(60));
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(GetHidden(), TestContext.Current.CancellationToken);

        var page = await ReadPageAsync(response);
        page.Items.Should().HaveCount(60);
        page.Next.Should().BeNull();
    }

    [Fact]
    public async Task GetHidden_MoreThanAPage_ReturnsSixtyAndANextCursorThatResumesAfterTheLastAsync()
    {
        var fixture = new TestFixture();
        var views = HiddenViews(61);
        fixture.Reader.ReadAsync(Arg.Any<Guid>(), new HiddenAssets(null, 61), Arg.Any<CancellationToken>()).Returns(views);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var first = await client.SendAsync(GetHidden(), TestContext.Current.CancellationToken);
        var page = await ReadPageAsync(first);
        using var second = await client.SendAsync(
            GetHidden($"?after={Uri.EscapeDataString(page.Next!)}"), TestContext.Current.CancellationToken);

        page.Items.Select(i => i.Asset.Id).Should().Equal(views[..60].Select(v => v.Id));
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        await fixture.Reader.Received(1).ReadAsync(
            UserId, new HiddenAssets(new KeysetCursor(views[59].HiddenAt!.Value, views[59].Id), 61), Arg.Any<CancellationToken>());
    }

    public static TheoryData<string> MalformedCursors { get; } =
    [
        "not a cursor!",
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes("2026-11-20T08:15:30Z")),
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes("2026-11-20T08:15:30Z 00000000000000000000000000000001 x")),
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes("yesterday 00000000000000000000000000000001")),
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes("2026-11-20T08:15:30Z 00000000-0000-0000-0000-000000000001")),
    ];

    [Theory]
    [MemberData(nameof(MalformedCursors))]
    public async Task GetHidden_MalformedCursor_ReturnsBadRequestWithoutReadingAsync(string after)
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(
            GetHidden($"?after={Uri.EscapeDataString(after)}"), TestContext.Current.CancellationToken);

        await ProblemAssertions.AssertFieldProblemAsync(
            response, 400, "invalid_cursor", "after", "after must be the next cursor of an earlier page.");
        await fixture.Reader.DidNotReceiveWithAnyArgs().ReadAsync(Guid.Empty, null!, CancellationToken.None);
    }

    [Fact]
    public async Task GetHidden_Anonymous_ReturnsUnauthorizedWithoutReadingAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.GetAsync("/api/v1/assets/hidden", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await fixture.Reader.DidNotReceiveWithAnyArgs().ReadAsync(Guid.Empty, null!, CancellationToken.None);
    }

    // ==========================================================================
    // GET undated (#941)
    // ==========================================================================

    private static readonly Instant ModifiedOn = Instant.FromUtc(2022, 10, 30, 21, 45, 10) + Duration.FromTicks(9876540);

    private static HttpRequestMessage GetUndated(string query = "")
        => AuthenticatedTestApp.Get($"/api/v1/assets/undated{query}", UserId);

    private static AssetView Undated(int n) => AssetViews.Image(Guid.Parse($"00000000-0000-0000-0000-{n:D12}"), new LocalDateTime(2019, 11, 12, 9, 0)) with
    {
        Year = null,
        Month = null,
        Day = null,
        DateCaptured = null,
        ModifiedAt = ModifiedOn - Duration.FromMinutes(n),
    };

    private static async Task<UndatedAssetsPageDto> ReadUndatedPageAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<UndatedAssetsPageDto>(NodaTimeJson, TestContext.Current.CancellationToken);
        page.Should().NotBeNull();
        return page;
    }

    [Fact]
    public async Task GetUndated_ReturnsEachAssetAloneWithItsModifiedTimeAndTheTotalAsync()
    {
        var fixture = new TestFixture();
        var view = Undated(0) with { BurstId = Guid.NewGuid(), IsLiked = true };
        fixture.Reader.ReadAsync(UserId, new UndatedAssets(After: null, Take: 61), Arg.Any<CancellationToken>()).Returns([view]);
        fixture.Reader.CountAsync(UserId, new UndatedAssets(After: null, Take: 60), Arg.Any<CancellationToken>()).Returns(1234);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(GetUndated(), TestContext.Current.CancellationToken);

        var page = await ReadUndatedPageAsync(response);
        var item = page.Items.Should().ContainSingle().Which;
        item.ModifiedAt.Should().Be(ModifiedOn);
        (item.Asset.Id, item.Asset.Year, item.Asset.Month, item.Asset.Day).Should().Be((view.Id, null, null, null));
        item.Asset.Burst.Should().BeNull();
        (item.Asset.Interaction.Liked, item.Asset.Interaction.Hidden).Should().Be((true, false));
        (page.Next, page.Total).Should().Be((null, 1234));
    }

    [Fact]
    public async Task GetUndated_MoreThanAPage_ReturnsSixtyAndANextCursorThatResumesAfterTheLastAsync()
    {
        var fixture = new TestFixture();
        AssetView[] views = [.. Enumerable.Range(1, 61).Select(Undated)];
        fixture.Reader.ReadAsync(Arg.Any<Guid>(), new UndatedAssets(null, 61), Arg.Any<CancellationToken>()).Returns(views);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var first = await client.SendAsync(GetUndated(), TestContext.Current.CancellationToken);
        var page = await ReadUndatedPageAsync(first);
        using var second = await client.SendAsync(
            GetUndated($"?after={Uri.EscapeDataString(page.Next!)}"), TestContext.Current.CancellationToken);

        page.Items.Select(i => i.Asset.Id).Should().Equal(views[..60].Select(v => v.Id));
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        await fixture.Reader.Received(1).ReadAsync(
            UserId, new UndatedAssets(new KeysetCursor(views[59].ModifiedAt, views[59].Id), 61), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetUndated_MalformedCursor_ReturnsBadRequestWithoutReadingAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(GetUndated("?after=not-a-cursor"), TestContext.Current.CancellationToken);

        await ProblemAssertions.AssertFieldProblemAsync(
            response, 400, "invalid_cursor", "after", "after must be the next cursor of an earlier page.");
        await fixture.Reader.DidNotReceiveWithAnyArgs().ReadAsync(Guid.Empty, null!, CancellationToken.None);
    }

    [Fact]
    public async Task GetUndated_Anonymous_ReturnsUnauthorizedWithoutReadingAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.GetAsync("/api/v1/assets/undated", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await fixture.Reader.DidNotReceiveWithAnyArgs().ReadAsync(Guid.Empty, null!, CancellationToken.None);
    }

    // ==========================================================================
    // GET soft-deleted (#341)
    // ==========================================================================

    private static readonly Instant LastSeen = Instant.FromUtc(2026, 11, 3, 18, 4, 5);

    private static HttpRequestMessage GetSoftDeleted(string query = "")
        => AuthenticatedTestApp.Get($"/api/v1/assets/soft-deleted{query}", UserId);

    private static async Task<SoftDeletedAssetsPageDto> ReadSoftDeletedPageAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<SoftDeletedAssetsPageDto>(NodaTimeJson, TestContext.Current.CancellationToken);
        page.Should().NotBeNull();
        return page;
    }

    [Fact]
    public async Task GetSoftDeleted_WithoutACursor_ReadsTheCallersFirstPageOfSixtyAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(GetSoftDeleted(), TestContext.Current.CancellationToken);

        var page = await ReadSoftDeletedPageAsync(response);
        page.Items.Should().BeEmpty();
        page.Next.Should().BeNull();
        await fixture.SoftDeleted.Received(1).ReadPageAsync(UserId, null, 60, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetSoftDeleted_ReturnsEachAssetWithItsPathWhenLastSeenAndWhyAsync()
    {
        var fixture = new TestFixture();
        var view = AssetViews.SoftDeleted(AssetId, LastSeen) with { Reason = SoftDeleteReason.Superseded };
        fixture.SoftDeleted.ReadPageAsync(UserId, null, 60, Arg.Any<CancellationToken>()).Returns(new SoftDeletedPage([view], null, 1));
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(GetSoftDeleted(), TestContext.Current.CancellationToken);

        (await ReadSoftDeletedPageAsync(response)).Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Id = AssetId,
            Path = "2019/IMG_0001.HEIC",
            LastSeenInStorage = LastSeen,
            Reason = "Superseded",
        });
    }

    [Fact]
    public async Task GetSoftDeleted_ReturnsTheTotalOfTheWholeListAsync()
    {
        var fixture = new TestFixture();
        fixture.SoftDeleted.ReadPageAsync(UserId, null, 60, Arg.Any<CancellationToken>()).Returns(new SoftDeletedPage([], null, 1240));
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(GetSoftDeleted(), TestContext.Current.CancellationToken);

        (await ReadSoftDeletedPageAsync(response)).Total.Should().Be(1240);
    }

    [Fact]
    public async Task GetSoftDeleted_NextCursor_ResumesAfterTheLastRowOfThePageAsync()
    {
        var fixture = new TestFixture();
        var last = new KeysetCursor(LastSeen, AssetId);
        fixture.SoftDeleted.ReadPageAsync(UserId, null, 60, Arg.Any<CancellationToken>()).Returns(new SoftDeletedPage([], last, 0));
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var first = await client.SendAsync(GetSoftDeleted(), TestContext.Current.CancellationToken);
        var next = (await ReadSoftDeletedPageAsync(first)).Next;
        using var second = await client.SendAsync(
            GetSoftDeleted($"?after={Uri.EscapeDataString(next!)}"), TestContext.Current.CancellationToken);

        second.StatusCode.Should().Be(HttpStatusCode.OK);
        await fixture.SoftDeleted.Received(1).ReadPageAsync(UserId, last, 60, Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(MalformedCursors))]
    public async Task GetSoftDeleted_MalformedCursor_ReturnsBadRequestWithoutReadingAsync(string after)
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(
            GetSoftDeleted($"?after={Uri.EscapeDataString(after)}"), TestContext.Current.CancellationToken);

        await ProblemAssertions.AssertFieldProblemAsync(
            response, 400, "invalid_cursor", "after", "after must be the next cursor of an earlier page.");
        await fixture.SoftDeleted.DidNotReceiveWithAnyArgs().ReadPageAsync(Guid.Empty, null, 0, CancellationToken.None);
    }

    [Fact]
    public async Task GetSoftDeleted_Anonymous_ReturnsUnauthorizedWithoutReadingAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.GetAsync("/api/v1/assets/soft-deleted", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await fixture.SoftDeleted.DidNotReceiveWithAnyArgs().ReadPageAsync(Guid.Empty, null, 0, CancellationToken.None);
    }

    // ==========================================================================
    // POST purges (#342)
    // ==========================================================================

    private static readonly Guid ConfigA = Guid.Parse("cccccccc-0000-0000-0000-00000000000a");
    private static readonly Guid ConfigB = Guid.Parse("cccccccc-0000-0000-0000-00000000000b");

    private static Guid Asset(int n) => Guid.Parse($"bbbbbbbb-0000-0000-0000-{n:D12}");

    private static HttpRequestMessage PostPurge(IEnumerable<Guid> assetIds, Guid? userId = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/assets/purges")
        {
            Content = JsonContent.Create(new { assetIds }),
        };
        request.Headers.Add(AuthenticatedTestApp.UserHeader, (userId ?? UserId).ToString());
        return request;
    }

    private static async Task<IReadOnlyList<Guid>> ReadAcceptedAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        response.Headers.Location.Should().BeNull();
        var body = await response.Content.ReadFromJsonAsync<PurgeAcceptedDto>(TestContext.Current.CancellationToken);
        return body!.Accepted;
    }

    private static void Queues(TestFixture fixture, Guid? refusedConfig = null)
        => fixture.Queue.EnqueueAsync(Arg.Any<AssetPurgePayload>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<AssetPurgePayload>().StorageConfigId == refusedConfig ? null : new Enqueued(Guid.NewGuid(), true));

    [Fact]
    public async Task PostPurge_ReturnsTheAcceptedIdsAndQueuesOnePurgePerConfigAsync()
    {
        var fixture = new TestFixture();
        Queues(fixture);
        fixture.SoftDeleted.ResolvePurgeAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new PurgeTarget(Asset(1), ConfigA), new PurgeTarget(Asset(2), ConfigB), new PurgeTarget(Asset(3), ConfigA)]);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(PostPurge([Asset(1), Asset(2), Asset(4)]), TestContext.Current.CancellationToken);

        (await ReadAcceptedAsync(response)).Should().Equal(Asset(1), Asset(2), Asset(3));
        var queued = fixture.Queue.ReceivedCalls()
            .Select(call => call.GetArguments())
            .Select(args => ((AssetPurgePayload)args[0]!, (Guid?)args[1]))
            .ToList();
        queued.Should().HaveCount(2);
        queued.Should().ContainSingle(q => q.Item1.StorageConfigId == ConfigA)
            .Which.Should().Match<(AssetPurgePayload Payload, Guid? By)>(q =>
                q.Payload.AssetIds.SequenceEqual(new[] { Asset(1), Asset(3) }) && q.By == UserId);
        queued.Should().ContainSingle(q => q.Item1.StorageConfigId == ConfigB)
            .Which.Item1.AssetIds.Should().Equal(Asset(2));
    }

    [Fact]
    public async Task PostPurge_AConfigDisabledMeanwhile_LeavesItsIdsOutAsync()
    {
        var fixture = new TestFixture();
        Queues(fixture, refusedConfig: ConfigA);
        fixture.SoftDeleted.ResolvePurgeAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new PurgeTarget(Asset(1), ConfigA), new PurgeTarget(Asset(2), ConfigB), new PurgeTarget(Asset(3), ConfigA)]);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(PostPurge([Asset(1), Asset(2), Asset(3)]), TestContext.Current.CancellationToken);

        (await ReadAcceptedAsync(response)).Should().Equal(Asset(2));
    }

    [Fact]
    public async Task PostPurge_ResolvesTheDistinctRequestedIdsForTheCallerAsync()
    {
        var fixture = new TestFixture();
        IReadOnlyCollection<Guid>? resolved = null;
        fixture.SoftDeleted.ResolvePurgeAsync(UserId, Arg.Do<IReadOnlyCollection<Guid>>(ids => resolved = ids), Arg.Any<CancellationToken>())
            .Returns([]);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(PostPurge([Asset(1), Asset(2), Asset(1)]), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        resolved.Should().Equal(Asset(1), Asset(2));
    }

    [Fact]
    public async Task PostPurge_NothingAccepted_QueuesNothingAsync()
    {
        var fixture = new TestFixture();
        fixture.SoftDeleted.ResolvePurgeAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([]);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(PostPurge([Asset(1)]), TestContext.Current.CancellationToken);

        (await ReadAcceptedAsync(response)).Should().BeEmpty();
        fixture.Queue.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task PostPurge_AThousandIds_IsAcceptedAsync()
    {
        var fixture = new TestFixture();
        fixture.SoftDeleted.ResolvePurgeAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([]);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(
            PostPurge([.. Enumerable.Range(1, 1000).Select(Asset)]), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task PostPurge_AThousandDistinctIdsAndARepeat_ReturnsBadRequestAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;
        var ids = Enumerable.Range(1, 1000).Select(Asset).ToList();

        using var response = await client.SendAsync(PostPurge([.. ids, ids[0]]), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    public static TheoryData<int> InvalidPurgeCounts { get; } = [0, 1001];

    [Theory]
    [MemberData(nameof(InvalidPurgeCounts))]
    public async Task PostPurge_NoneOrMoreThanAThousandIds_ReturnsBadRequestWithoutResolvingAsync(int count)
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(PostPurge(Enumerable.Range(1, count).Select(Asset)), TestContext.Current.CancellationToken);

        await ProblemAssertions.AssertFieldProblemAsync(
            response, 400, "invalid_asset_count", "assetIds", "assetIds must hold from 1 to 1000 ids.");
        fixture.SoftDeleted.ReceivedCalls().Should().BeEmpty();
        fixture.Queue.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task PostPurge_Anonymous_ReturnsUnauthorizedWithoutResolvingAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.PostAsJsonAsync(
            "/api/v1/assets/purges", new { assetIds = new[] { Asset(1) } }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        fixture.SoftDeleted.ReceivedCalls().Should().BeEmpty();
    }

    // ==========================================================================
    // PATCH interactions (#574)
    // ==========================================================================

    private static HttpRequestMessage PatchInteractions(IEnumerable<Guid> assetIds, bool hidden = false)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, "/api/v1/assets/interactions")
        {
            Content = JsonContent.Create(new { assetIds, hidden }),
        };
        request.Headers.Add(AuthenticatedTestApp.UserHeader, UserId.ToString());
        return request;
    }

    private static async Task<IReadOnlyList<Guid>> ReadAppliedAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<InteractionsAppliedDto>(TestContext.Current.CancellationToken);
        return body!.Applied;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PatchInteractions_SetsHiddenOnTheDistinctIdsForTheCallerAndReturnsTheAppliedAsync(bool hidden)
    {
        var fixture = new TestFixture();
        IReadOnlyCollection<Guid>? requested = null;
        fixture.Interactions.SetHiddenAsync(UserId, Arg.Do<IReadOnlyCollection<Guid>>(ids => requested = ids), hidden, Arg.Any<CancellationToken>())
            .Returns([Asset(2)]);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(
            PatchInteractions([Asset(1), Asset(2), Asset(1)], hidden), TestContext.Current.CancellationToken);

        (await ReadAppliedAsync(response)).Should().Equal(Asset(2));
        requested.Should().Equal(Asset(1), Asset(2));
    }

    [Fact]
    public async Task PatchInteractions_AThousandIds_IsAppliedAsync()
    {
        var fixture = new TestFixture();
        fixture.Interactions.SetHiddenAsync(UserId, Arg.Any<IReadOnlyCollection<Guid>>(), false, Arg.Any<CancellationToken>())
            .Returns([]);
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(
            PatchInteractions([.. Enumerable.Range(1, 1000).Select(Asset)]), TestContext.Current.CancellationToken);

        (await ReadAppliedAsync(response)).Should().BeEmpty();
    }

    [Fact]
    public async Task PatchInteractions_AThousandDistinctIdsAndARepeat_ReturnsBadRequestAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;
        var ids = Enumerable.Range(1, 1000).Select(Asset).ToList();

        using var response = await client.SendAsync(PatchInteractions([.. ids, ids[0]]), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        fixture.Interactions.ReceivedCalls().Should().BeEmpty();
    }

    public static TheoryData<int> InvalidInteractedCounts { get; } = [0, 1001];

    [Theory]
    [MemberData(nameof(InvalidInteractedCounts))]
    public async Task PatchInteractions_NoneOrMoreThanAThousandIds_ReturnsBadRequestWithoutAWriteAsync(int count)
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(
            PatchInteractions(Enumerable.Range(1, count).Select(Asset)), TestContext.Current.CancellationToken);

        await ProblemAssertions.AssertFieldProblemAsync(
            response, 400, "invalid_asset_count", "assetIds", "assetIds must hold from 1 to 1000 ids.");
        fixture.Interactions.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task PatchInteractions_Anonymous_ReturnsUnauthorizedWithoutAWriteAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.PatchAsJsonAsync(
            "/api/v1/assets/interactions", new { assetIds = new[] { Asset(1) }, hidden = false }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        fixture.Interactions.ReceivedCalls().Should().BeEmpty();
    }
}
