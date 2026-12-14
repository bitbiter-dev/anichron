using Anichron.API.Endpoints;
using Anichron.API.Tests.Unit.Infrastructure;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.Extensions.DependencyInjection;
using System.Net;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class LibraryEndpointsTests
{
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid PhotoId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid VideoId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid LiveId = Guid.Parse("00000000-0000-0000-0000-000000000003");

    private static Shelf Empty => new(0, [], false);

    private sealed class TestFixture
    {
        public ILibraryReader Reader { get; } = Substitute.For<ILibraryReader>();
        public ILibraryVisitWriter Writer { get; } = Substitute.For<ILibraryVisitWriter>();

        public TestFixture()
            => Reader.ReadAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new Library(Empty, Empty, Empty));

        public Task<AuthenticatedTestApp> StartAsync()
            => AuthenticatedTestApp.StartAsync(api => api.MapLibraryEndpoints(), services =>
            {
                services.AddSingleton(Reader);
                services.AddSingleton(Writer);
            });
    }

    private static HttpRequestMessage PutVisit(string list)
    {
        var request = AuthenticatedTestApp.Get($"/api/v1/library/{list}/visit", UserId);
        request.Method = HttpMethod.Put;
        return request;
    }

    // ==========================================================================
    // GET /library
    // ==========================================================================

    [Fact]
    public async Task Get_AnswersEachShelfForTheCallerAsync()
    {
        var fixture = new TestFixture();
        var photo = AssetViews.Picture(PhotoId) with { HasThumbnail = true, Blurhash = "LEHV6n" };
        var video = AssetViews.Picture(VideoId) with { MediaType = MediaType.Video };
        var live = AssetViews.Picture(LiveId) with
        {
            MediaType = MediaType.LivePhoto,
            PairedMovId = VideoId,
            PairedMovContentHash = "m0v",
            PairedMovHasVideo = true,
        };
        fixture.Reader.ReadAsync(UserId, Arg.Any<CancellationToken>()).Returns(new Library(
            new Shelf(7, [photo], false),
            new Shelf(2, [video, live], true),
            new Shelf(0, [], false)));
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(AuthenticatedTestApp.Get("/api/v1/library", UserId), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<LibraryDto>(TestContext.Current.CancellationToken);
        body.Should().BeEquivalentTo(new LibraryDto(
            new ShelfDto(7, [new ShelfCoverDto(PhotoId, "Image", $"proxies/{PhotoId}/thumbnail?v=0123456789abcdef", "LEHV6n")], false),
            new ShelfDto(2, [new ShelfCoverDto(VideoId, "Video", null, null), new ShelfCoverDto(LiveId, "LivePhoto", null, null)], true),
            new ShelfDto(0, [], false)));
    }

    [Fact]
    public async Task Get_SpellsTheFieldsInCamelCaseAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(AuthenticatedTestApp.Get("/api/v1/library", UserId), TestContext.Current.CancellationToken);

        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be(
            /*lang=json,strict*/ """{"hidden":{"total":0,"covers":[],"new":false},"removed":{"total":0,"covers":[],"new":false},"undated":{"total":0,"covers":[],"new":false}}""");
    }

    [Fact]
    public async Task Get_Anonymous_ReturnsUnauthorizedAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.GetAsync("/api/v1/library", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await fixture.Reader.DidNotReceiveWithAnyArgs().ReadAsync(Guid.Empty, CancellationToken.None);
    }

    // ==========================================================================
    // PUT /library/{list}/visit
    // ==========================================================================

    [Theory]
    [InlineData("removed", LibraryList.Removed)]
    [InlineData("undated", LibraryList.Undated)]
    public async Task Visit_KnownList_MarksItForTheCallerAsync(string slug, LibraryList list)
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(PutVisit(slug), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await fixture.Writer.Received(1).MarkVisitedAsync(UserId, list, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("Removed")]
    [InlineData("other")]
    public async Task Visit_UnknownList_ReturnsNotFoundWithoutWritingAsync(string slug)
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(PutVisit(slug), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await fixture.Writer.DidNotReceiveWithAnyArgs().MarkVisitedAsync(Guid.Empty, default, CancellationToken.None);
    }

    [Fact]
    public async Task Visit_Anonymous_ReturnsUnauthorizedAsync()
    {
        var fixture = new TestFixture();
        await using var app = await fixture.StartAsync();
        using var client = app.Client;

        using var response = await client.PutAsync("/api/v1/library/removed/visit", content: null, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await fixture.Writer.DidNotReceiveWithAnyArgs().MarkVisitedAsync(Guid.Empty, default, CancellationToken.None);
    }
}
