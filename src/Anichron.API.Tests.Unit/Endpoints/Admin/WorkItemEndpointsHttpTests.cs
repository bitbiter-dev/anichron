using Anichron.API.Endpoints;
using Anichron.API.Endpoints.Admin;
using Anichron.API.Security;
using Anichron.API.Settings;
using Anichron.API.Tests.Unit.Infrastructure;
using Anichron.API.Tests.Unit.Security;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Time;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Anichron.API.Tests.Unit.Endpoints.Admin;

public sealed class WorkItemEndpointsHttpTests
{
    private static readonly Instant Start = Instant.FromUtc(2026, 10, 18, 9, 0);
    private static readonly Guid AdminId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid UserId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid ItemId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ConfigId = Guid.Parse("c1000000-0000-0000-0000-000000000000");

    private readonly IWorkItemReader reader = Substitute.For<IWorkItemReader>();
    private readonly IWorkItemCanceller canceller = Substitute.For<IWorkItemCanceller>();
    private readonly RecordingQueue queue = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static WorkItemView Succeeded
        => new(ItemId, WorkKind.Crawl, null, null, null, null, Start, WorkItemStatus.Succeeded, 1, 0, "all@host",
            Start, Start + Duration.FromSeconds(9), Start + Duration.FromSeconds(9), new WorkProgress(8, 8),
            /*lang=json,strict*/ """{"found": 8}""", null, null);

    private static IAccessTokenCheck CurrentStamp()
    {
        var check = Substitute.For<IAccessTokenCheck>();
        check.IsCurrentAsync(new AccessToken(AdminId, SignedIn.Stamp, SignedIn.ValidForever, IsAdmin: true, MustChangePassword: false), Arg.Any<CancellationToken>()).Returns(true);
        return check;
    }

    private Task<AuthenticatedTestApp> StartAsync()
        => AuthenticatedTestApp.StartAsync(api => api.MapWorkItemEndpoints(), services =>
        {
            services.AddSingleton(reader);
            services.AddSingleton(canceller);
            services.AddSingleton<TimeProvider>(new FakeTimeProvider());
            services.AddSingleton(CurrentStamp());
            services.AddSingleton(Options.Create(new WorkItemEventsSettings()));
            services.AddScoped<WorkItemEvents>();
            services.AddSingleton<IWorkQueue>(queue);
            services.AddSingleton<QueueableWork>();
        });

    [Fact]
    public async Task List_BindsTheGroupAndPagingFromTheQueryAsync()
    {
        var last = new KeysetCursor(Instant.FromUtc(2026, 10, 18, 9, 0), Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
        reader.ListAsync(Arg.Any<WorkItemQuery>(), Arg.Any<CancellationToken>()).Returns(new KeysetPage<WorkItemView>([Succeeded], last));
        await using var app = await StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(
            AuthenticatedTestApp.GetAsAdmin($"/api/v1/admin/work-items?group=Finished&after={KeysetCursors.Format(last)}&pageSize=10", AdminId), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await reader.Received(1).ListAsync(
            new WorkItemQuery(WorkItemGroup.Finished, last, Size: 10), Arg.Any<CancellationToken>());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.GetProperty("next").GetString().Should().Be(KeysetCursors.Format(last));
        body.RootElement.GetProperty("streamFrom").GetString().Should().Be("1970-01-01T00:00:00Z");
        var item = body.RootElement.GetProperty("items")[0];
        item.GetProperty("status").GetString().Should().Be("Succeeded");
        item.GetProperty("result").GetProperty("kind").GetString().Should().Be("Crawl");
        item.GetProperty("result").GetProperty("found").GetInt32().Should().Be(8);
    }

    [Fact]
    public async Task Find_ResultWithAnInstant_SendsItAsAnIsoStringAsync()
    {
        reader.FindAsync(ItemId, Arg.Any<CancellationToken>()).Returns(Succeeded with
        {
            Kind = WorkKind.WorkItemRetention,
            Result = /*lang=json,strict*/ """{"deleted": 2, "finishedBefore": "2026-10-11T09:00:00Z", "workersForgotten": 1}""",
        });
        await using var app = await StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(AuthenticatedTestApp.GetAsAdmin($"/api/v1/admin/work-items/{ItemId}", AdminId), Ct);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.GetProperty("result").GetRawText().Should().Be(
            /*lang=json,strict*/ """{"kind":"WorkItemRetention","deleted":2,"finishedBefore":"2026-10-11T09:00:00Z","workersForgotten":1}""");
    }

    [Theory]
    [InlineData("/api/v1/admin/work-items?group=Sleeping", "admin", 400)]
    [InlineData("/api/v1/admin/work-items", "admin", 400)]
    [InlineData("/api/v1/admin/work-items?group=Active", "anonymous", 401)]
    [InlineData("/api/v1/admin/work-items?group=Active", "user", 403)]
    [InlineData("/api/v1/admin/work-items/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", "admin", 404)]
    public async Task AnErrorWithoutABody_IsAProblemAsync(string path, string caller, int status)
    {
        await using var app = await StartAsync();
        using var client = app.Client;
        using var request = caller switch
        {
            "admin" => AuthenticatedTestApp.GetAsAdmin(path, AdminId),
            "user" => AuthenticatedTestApp.Get(path, UserId),
            _ => new HttpRequestMessage(HttpMethod.Get, path),
        };

        using var response = await client.SendAsync(request, Ct);

        await ProblemAssertions.AssertStatusProblemAsync(response, status);
    }

    [Theory]
    [InlineData("?group=Sleeping")]
    [InlineData("")]
    public async Task List_UnknownOrMissingGroup_IsABadRequestAsync(string query)
    {
        await using var app = await StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(
            AuthenticatedTestApp.GetAsAdmin($"/api/v1/admin/work-items{query}", AdminId), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await reader.DidNotReceiveWithAnyArgs().ListAsync(default!, Ct);
    }

    [Fact]
    public async Task Counts_SendsEachGroupsCountAsync()
    {
        reader.CountsAsync(Arg.Any<CancellationToken>()).Returns(new WorkItemCounts(Active: 3, Finished: 15));
        await using var app = await StartAsync();
        using var client = app.Client;

        using var response = await client.SendAsync(AuthenticatedTestApp.GetAsAdmin("/api/v1/admin/work-items/counts", AdminId), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Be(/*lang=json,strict*/ """{"active":3,"finished":15}""");
    }

    [Theory]
    [InlineData("GET", "/api/v1/admin/work-items?group=Active")]
    [InlineData("GET", "/api/v1/admin/work-items/counts")]
    [InlineData("GET", "/api/v1/admin/work-items/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")]
    [InlineData("GET", "/api/v1/admin/work-items/events")]
    [InlineData("POST", "/api/v1/admin/work-items/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/cancel")]
    public async Task EveryRoute_ForANonAdmin_IsForbiddenAsync(string method, string path)
    {
        await using var app = await StartAsync();
        using var client = app.Client;
        using var request = AuthenticatedTestApp.Get(path, AdminId);
        request.Method = new HttpMethod(method);

        using var response = await client.SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await canceller.DidNotReceive().CancelAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cancel_PostedByAnAdmin_CancelsTheItemInThePathAsync()
    {
        canceller.CancelAsync(ItemId, Arg.Any<CancellationToken>()).Returns(CancelOutcome.Finished);
        reader.FindAsync(ItemId, Arg.Any<CancellationToken>()).Returns(Succeeded);
        await using var app = await StartAsync();
        using var client = app.Client;
        using var request = AuthenticatedTestApp.GetAsAdmin($"/api/v1/admin/work-items/{ItemId}/cancel", AdminId);
        request.Method = HttpMethod.Post;

        using var response = await client.SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.GetProperty("status").GetString().Should().Be("Succeeded");
    }

    [Fact]
    public async Task Events_ResumeFromLastEventIdAndFrameEachItemAsync()
    {
        var polls = 0;
        reader.UpdatedSinceAsync(Arg.Any<Instant>(), Arg.Any<CancellationToken>())
              .Returns(_ => ++polls == 1 ? [Succeeded] : Array.Empty<WorkItemView>());
        await using var timeline = new Timeline();
        await using var app = await StartAsync();
        using var client = app.Client;
        using var request = AuthenticatedTestApp.GetAsAdmin("/api/v1/admin/work-items/events", AdminId);
        request.Headers.Add("Last-Event-ID", "2026-10-18T09:00:05Z");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);

        timeline.Watch(Task.Run(async () => timeline.Record(Describe(await FirstFrameAsync(response))), CancellationToken.None));

        await timeline.ExpectAsync(new Called(
            "event: work-item | id: 2026-10-18T09:00:09Z | aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa Crawl 8"));
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/event-stream");
        await reader.Received(1).UpdatedSinceAsync(Start - Duration.FromSeconds(5), Arg.Any<CancellationToken>());
    }

    private static HttpRequestMessage PostAsAdmin(string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/admin/work-items")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(AuthenticatedTestApp.UserHeader, AdminId.ToString());
        request.Headers.Add(AuthenticatedTestApp.AdminHeader, "true");
        return request;
    }

    private async Task<HttpResponseMessage> PostAsync(string json)
    {
        reader.FindAsync(ItemId, Arg.Any<CancellationToken>()).Returns(Succeeded);
        await using var app = await StartAsync();
        using var client = app.Client;
        using var request = PostAsAdmin(json);
        return await client.SendAsync(request, Ct);
    }

    [Theory]
    [InlineData(WorkKind.Crawl)]
    [InlineData(WorkKind.BurstDetection)]
    [InlineData(WorkKind.CompactPreview)]
    public async Task QueueWork_QueueableKindByName_QueuesItForTheConfigAsync(WorkKind kind)
    {
        using var response = await PostAsync($$"""{"kind":"{{kind}}","storageConfigId":"{{ConfigId}}"}""");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location!.ToString().Should().Be($"/api/v1/admin/work-items/{ItemId}");
        queue.Enqueued.Should().Equal((kind, (Guid?)ConfigId, (Guid?)AdminId));
    }

    [Fact]
    public async Task QueueWork_KindAsInteger_IsABadRequestAsync()
    {
        using var response = await PostAsync($$"""{"kind":{{(int)WorkKind.BurstDetection}},"storageConfigId":"{{ConfigId}}"}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        queue.Enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task QueueWork_KindNotQueueable_IsABadRequestWithItsCodeAsync()
    {
        using var response = await PostAsync($$"""{"kind":"TokenCleanup","storageConfigId":"{{ConfigId}}"}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.GetProperty("errors").GetProperty("kind")[0].GetString().Should().Be("kind_not_queueable");
        queue.Enqueued.Should().BeEmpty();
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"kind":"Nonsense","storageConfigId":"c1000000-0000-0000-0000-000000000000"}""")]
    [InlineData(/*lang=json,strict*/ """{"storageConfigId":"c1000000-0000-0000-0000-000000000000"}""")]
    public async Task QueueWork_BodyThatDoesNotBind_IsABadRequestAsync(string json)
    {
        using var response = await PostAsync(json);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        queue.Enqueued.Should().BeEmpty();
    }

    private static string Describe(List<string> frame)
    {
        var data = frame.Single(line => line.StartsWith("data: ", StringComparison.Ordinal));
        using var json = JsonDocument.Parse(data["data: ".Length..]);
        var result = json.RootElement.GetProperty("result");
        var item = $"{json.RootElement.GetProperty("id").GetGuid()} {result.GetProperty("kind").GetString()} {result.GetProperty("found").GetInt32()}";
        return string.Join(" | ", frame.Where(line => line != data).Order(StringComparer.Ordinal).Append(item));
    }

    private static async Task<List<string>> FirstFrameAsync(HttpResponseMessage response)
    {
        using var stream = new StreamReader(await response.Content.ReadAsStreamAsync(Ct));
        var lines = new List<string>();
        while (await stream.ReadLineAsync(Ct) is { Length: > 0 } line)
            lines.Add(line);
        return lines;
    }

    private sealed class RecordingQueue : IWorkQueue
    {
        public List<(WorkKind Kind, Guid? StorageConfigId, Guid? RequestedBy)> Enqueued { get; } = [];

        public Task<Enqueued?> EnqueueAsync<TPayload>(TPayload payload, Guid? requestedBy, CancellationToken ct)
            where TPayload : IWorkPayload
        {
            Enqueued.Add((TPayload.Kind, payload.StorageConfigId, requestedBy));
            return Task.FromResult<Enqueued?>(new Enqueued(ItemId, Created: true));
        }
    }
}
