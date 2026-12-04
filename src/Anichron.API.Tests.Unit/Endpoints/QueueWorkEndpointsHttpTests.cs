using Anichron.API.Endpoints;
using Anichron.API.Tests.Unit.Infrastructure;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Anichron.API.Tests.Unit.Endpoints;

public sealed class QueueWorkEndpointsHttpTests
{
    private static readonly Guid AdminId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid ConfigId = Guid.Parse("c1000000-0000-0000-0000-000000000000");
    private static readonly Guid ItemId = Guid.Parse("10000000-0000-0000-0000-000000000000");
    private static readonly Instant Start = Instant.FromUtc(2026, 10, 27, 9, 0);

    private readonly IUserStorageConfigRepository configs = Substitute.For<IUserStorageConfigRepository>();
    private readonly IWorkQueue queue = Substitute.For<IWorkQueue>();
    private readonly IWorkItemReader items = Substitute.For<IWorkItemReader>();

    public QueueWorkEndpointsHttpTests()
    {
        configs.FindByIdAsync(ConfigId, Arg.Any<CancellationToken>())
            .Returns(new UserStorageConfig { Id = ConfigId, UserId = AdminId, RootPath = "/data/originals/alice", IsActive = true });
        queue.EnqueueAsync(Arg.Any<BurstDetectionPayload>(), AdminId, Arg.Any<CancellationToken>())
            .Returns(new Enqueued(ItemId, Created: true));
        items.FindAsync(ItemId, Arg.Any<CancellationToken>()).Returns(new WorkItemView(
            ItemId, WorkKind.BurstDetection, ConfigId, AdminId, "alice", "alice", Start, WorkItemStatus.Queued, 0, 0, null, null, null, Start,
            WorkProgress.None, null, null, null));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<AuthenticatedTestApp> StartAsync()
        => AuthenticatedTestApp.StartAsync(api => api.MapWorkItemEndpoints(), services =>
        {
            services.AddSingleton(configs);
            services.AddSingleton(queue);
            services.AddSingleton(items);
        });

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
        await using var app = await StartAsync();
        using var client = app.Client;
        using var request = PostAsAdmin(json);
        return await client.SendAsync(request, Ct);
    }

    [Fact]
    public async Task QueueWork_KindByName_QueuesItAsync()
    {
        using var response = await PostAsync($$"""{"kind":"BurstDetection","storageConfigId":"{{ConfigId}}"}""");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location!.ToString().Should().Be($"/api/v1/admin/work-items/{ItemId}");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.GetProperty("kind").GetString().Should().Be("BurstDetection");
        await queue.Received(1).EnqueueAsync(new BurstDetectionPayload(ConfigId), AdminId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task QueueWork_KindAsInteger_IsABadRequestAsync()
    {
        using var response = await PostAsync($$"""{"kind":{{(int)WorkKind.BurstDetection}},"storageConfigId":"{{ConfigId}}"}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        queue.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task QueueWork_KindNotRequestable_IsABadRequestWithItsCodeAsync()
    {
        using var response = await PostAsync($$"""{"kind":"TokenCleanup","storageConfigId":"{{ConfigId}}"}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.GetProperty("errors").GetProperty("kind")[0].GetString().Should().Be("kind_not_queueable");
        queue.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"kind":"Nonsense","storageConfigId":"c1000000-0000-0000-0000-000000000000"}""")]
    [InlineData(/*lang=json,strict*/ """{"storageConfigId":"c1000000-0000-0000-0000-000000000000"}""")]
    public async Task QueueWork_BodyThatDoesNotBind_IsABadRequestAsync(string json)
    {
        using var response = await PostAsync(json);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        queue.ReceivedCalls().Should().BeEmpty();
    }
}
