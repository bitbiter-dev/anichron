using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Middlewares;

public sealed class ContentHashingMiddlewareTests
{
    private static readonly UserStorageConfig Config = new() { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" };

    private readonly MockFileSystem fileSystem = new();

    private IngestionContext Single(string name, byte[] content)
    {
        fileSystem.AddFile($"/abs/{name}", new MockFileData(content));
        return new()
        {
            Item = new SingleFileItem($"/abs/{name}", name, MediaType.Image),
            Config = Config,
            AttemptId = Guid.Empty,
            Space = ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.Held(fileSystem, $"/abs/{name}"),
        };
    }

    private static Task HashAsync(IngestionContext context)
        => new ContentHashingMiddleware().InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);

    // ==========================================================================
    // InvokeAsync
    // ==========================================================================

    [Fact]
    public async Task InvokeAsync_Always_CallsNextAsync()
    {
        var nextCalled = false;
        Task NextAsync(IngestionContext ctx, CancellationToken ct)
        {
            _ = (ctx, ct);
            nextCalled = true;
            return Task.CompletedTask;
        }

        await new ContentHashingMiddleware().InvokeAsync(Single("photo.jpg", [0x01, 0x02, 0x03]), NextAsync, CancellationToken.None);

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_Always_SetsTheXxHash64OfTheHeldFileAsync()
    {
        var context = Single("photo.jpg", [0x01, 0x02, 0x03]);

        await HashAsync(context);

        context.ContentHash.Should().Be(Convert.ToHexStringLower(System.IO.Hashing.XxHash64.Hash([0x01, 0x02, 0x03])));
    }

    [Fact]
    public async Task InvokeAsync_DifferentContent_ProducesDifferentHashAsync()
    {
        var (a, b) = (Single("a.jpg", [0x01, 0x02]), Single("b.jpg", [0x03, 0x04]));

        await HashAsync(a);
        await HashAsync(b);

        a.ContentHash.Should().NotBe(b.ContentHash);
    }

    [Fact]
    public async Task InvokeAsync_LivePhotoPairItem_SetsTheVideosHashAsync()
    {
        fileSystem.AddFile("/abs/photo.heic", new MockFileData([0x01, 0x02]));
        fileSystem.AddFile("/abs/photo.mov", new MockFileData([0x03, 0x04]));
        var item = new LivePhotoPairItem("/abs/photo.heic", "photo.heic", "/abs/photo.mov", "photo.mov");
        var context = new IngestionContext
        {
            Item = item,
            Config = Config,
            AttemptId = Guid.Empty,
            Space = ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.Held(fileSystem, "/abs/photo.heic"),
            Secondary = new(item.SecondaryFile!, FakeOriginalFiles.Held(fileSystem, "/abs/photo.mov")),
        };

        await HashAsync(context);

        context.SecondaryHash.Should().Be(Convert.ToHexStringLower(System.IO.Hashing.XxHash64.Hash([0x03, 0x04])));
    }
}
