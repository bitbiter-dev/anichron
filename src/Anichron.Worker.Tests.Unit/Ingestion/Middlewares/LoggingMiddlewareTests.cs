using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Middlewares;

public sealed class LoggingMiddlewareTests
{
    private static IngestionContext MakeContext(string absolutePath = "/abs/photo.jpg") => new()
    {
        Item = new SingleFileItem(absolutePath, "photo.jpg", MediaType.Image),
        Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
        AttemptId = Guid.NewGuid(),
        Space = ProxySpaces.Roomy(),
        Original = FakeOriginalFiles.AsFound(new MockFileSystem(), absolutePath),
    };

    // ==========================================================================
    // InvokeAsync
    // ==========================================================================

    [Fact]
    public async Task InvokeAsync_Always_CallsNextAsync()
    {
        var middleware = new LoggingMiddleware(Substitute.For<ILogger<LoggingMiddleware>>());
        var nextCalled = false;
        Task nextAsync(IngestionContext context, CancellationToken ct)
        {
            _ = (context, ct);
            nextCalled = true;
            return Task.CompletedTask;
        }

        await middleware.InvokeAsync(MakeContext(), nextAsync, CancellationToken.None);

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_WhenNextThrows_ExceptionPropagatesAsync()
    {
        var middleware = new LoggingMiddleware(Substitute.For<ILogger<LoggingMiddleware>>());
        static Task nextAsync(IngestionContext context, CancellationToken ct)
        {
            _ = (context, ct);
            throw new InvalidOperationException("downstream error");
        }

        var act = async () => await middleware.InvokeAsync(MakeContext(), nextAsync, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("downstream error");
    }

    // ==========================================================================
    // Log output
    // ==========================================================================

    [Fact]
    public async Task InvokeAsync_Always_LogsStartMessageContainingPathAsync()
    {
        var logger = new FakeLogger<LoggingMiddleware>();
        var middleware = new LoggingMiddleware(logger);
        static Task nextAsync(IngestionContext context, CancellationToken ct)
        {
            _ = (context, ct);
            return Task.CompletedTask;
        }

        await middleware.InvokeAsync(MakeContext("/abs/photo.jpg"), nextAsync, CancellationToken.None);

        logger.Collector.GetSnapshot().Should().Contain(entry =>
            entry.Level == LogLevel.Debug && entry.Message.Contains("/abs/photo.jpg"));
    }

    [Fact]
    public async Task InvokeAsync_WhenNextCompletes_LogsCompletionMessageAsync()
    {
        var logger = new FakeLogger<LoggingMiddleware>();
        var middleware = new LoggingMiddleware(logger);
        static Task nextAsync(IngestionContext context, CancellationToken ct)
        {
            _ = (context, ct);
            return Task.CompletedTask;
        }

        await middleware.InvokeAsync(MakeContext("/abs/photo.jpg"), nextAsync, CancellationToken.None);

        logger.Collector.GetSnapshot().Should().HaveCount(2);
    }

    [Fact]
    public async Task InvokeAsync_WhenNextThrows_OnlyLogsStartMessageAsync()
    {
        var logger = new FakeLogger<LoggingMiddleware>();
        var middleware = new LoggingMiddleware(logger);
        static Task nextAsync(IngestionContext context, CancellationToken ct)
        {
            _ = (context, ct);
            throw new InvalidOperationException();
        }

        try
        { await middleware.InvokeAsync(MakeContext(), nextAsync, CancellationToken.None); }
        catch (InvalidOperationException exception) { _ = exception; }

        logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Message.Should().Contain("Ingesting");
    }
}
