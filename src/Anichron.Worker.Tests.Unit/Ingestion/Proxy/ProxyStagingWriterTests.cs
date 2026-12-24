using Anichron.Core;
using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using Microsoft.Extensions.Logging;
using NodaTime;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class ProxyStagingWriterTests
{
    private sealed class TestFixture
    {
        public MockFileSystem FileSystem { get; init; } = new();
        public Instant Now { get; } = Instant.FromUtc(2026, 9, 21, 8, 0, 0);
        public IClock Clock { get; }
        public IGuidFactory GuidFactory { get; } = Substitute.For<IGuidFactory>();

        public TestFixture()
        {
            var clock = Substitute.For<IClock>();
            clock.GetCurrentInstant().Returns(Now);
            Clock = clock;
        }

        public ProxyStagingWriter Build()
            => new(FileSystem,
                   Clock,
                   GuidFactory,
                   Substitute.For<ILogger<ProxyStagingWriter>>());
    }

    private static readonly Guid OwnerId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static readonly Guid AttemptId = Guid.Parse("abababab-abab-abab-abab-abababababab");

    private static IngestionContext MakeContext() => new()
    {
        Item = new SingleFileItem("/data/originals/mira/photo.jpg", "photo.jpg", MediaType.Image),
        Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/data/originals/mira" },
        AttemptId = AttemptId,
        Space = ProxySpaces.Roomy(),
        Original = FakeOriginalFiles.AsFound(new MockFileSystem(), "/data/originals/mira/photo.jpg"),
        ContentHash = "0123456789abcdef",
    };

    private static Func<string, CancellationToken, Task> Writing(IFileSystem fileSystem, byte[] bytes)
        => (temporaryPath, token) => fileSystem.File.WriteAllBytesAsync(temporaryPath, bytes, token);

    // ==========================================================================
    // TemporaryPathFor
    // ==========================================================================

    [Fact]
    public void TemporaryPathFor_AppendsTheAttemptAndTheTemporarySuffix()
    {
        ProxyStagingWriter.TemporaryPathFor("/data/proxies/ab/cd/thumbnail.jpg", AttemptId)
            .Should().Be("/data/proxies/ab/cd/thumbnail.jpg.abababababababababababababababab.tmp");
    }

    [Fact]
    public void TemporaryFilesOf_MatchesOnlyThatAttemptsTemporaryFiles()
    {
        ProxyStagingWriter.TemporaryFilesOf(AttemptId).Should().Be("*.abababababababababababababababab.tmp");
    }

    // ==========================================================================
    // WriteAsync
    // ==========================================================================

    [Fact]
    public async Task WriteAsync_HandsTheProducerATemporaryPathAsync()
    {
        var fixture = new TestFixture();
        var producedPath = string.Empty;

        await fixture.Build().WriteAsync(
            MakeContext(), OwnerId,
            "ab/cd/thumbnail.jpg",
            ProxyType.Thumbnail,
            (temporaryPath, token) =>
            {
                producedPath = temporaryPath;
                return fixture.FileSystem.File.WriteAllBytesAsync(temporaryPath, [0x01], token);
            },
            CancellationToken.None);

        producedPath.Should().Be("/data/proxies/ab/cd/thumbnail.jpg.abababababababababababababababab.tmp");
    }

    [Fact]
    public async Task WriteAsync_RenamesTheCompletedFileIntoPlaceAsync()
    {
        var fixture = new TestFixture();

        await fixture.Build().WriteAsync(
            MakeContext(), OwnerId, "ab/cd/thumbnail.jpg", ProxyType.Thumbnail,
            Writing(fixture.FileSystem, [0x01, 0x02]), CancellationToken.None);

        fixture.FileSystem.FileExists("/data/proxies/ab/cd/thumbnail.jpg").Should().BeTrue();
        fixture.FileSystem.FileExists("/data/proxies/ab/cd/thumbnail.jpg.abababababababababababababababab.tmp").Should().BeFalse();
    }

    [Fact]
    public async Task WriteAsync_PathOutsideTheProxyRoot_IsRefusedBeforeAnyWriteAsync()
    {
        var fixture = new TestFixture();
        var produced = false;
        var context = MakeContext();

        var write = () => fixture.Build().WriteAsync(
            context, OwnerId, "../originals/mira/thumbnail.jpg", ProxyType.Thumbnail,
            (_, _) =>
            {
                produced = true;
                return Task.CompletedTask;
            },
            CancellationToken.None);

        await write.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Proxy path ../originals/mira/thumbnail.jpg resolves outside the proxy root.");
        produced.Should().BeFalse();
        fixture.FileSystem.AllPaths.Should().NotContain(p => p.StartsWith("/data/originals", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WriteAsync_CreatesTheProxyDirectoryAsync()
    {
        var fixture = new TestFixture();

        await fixture.Build().WriteAsync(
            MakeContext(), OwnerId, "ab/cd/thumbnail.jpg", ProxyType.Thumbnail,
            Writing(fixture.FileSystem, [0x01]), CancellationToken.None);

        fixture.FileSystem.Directory.Exists("/data/proxies/ab/cd").Should().BeTrue();
    }

    [Fact]
    public async Task WriteAsync_ExistingProxy_IsOverwrittenByTheRetryAsync()
    {
        var fixture = new TestFixture();
        fixture.FileSystem.AddFile("/data/proxies/ab/cd/thumbnail.jpg", new MockFileData([0xFF, 0xFF, 0xFF]));

        await fixture.Build().WriteAsync(
            MakeContext(), OwnerId, "ab/cd/thumbnail.jpg", ProxyType.Thumbnail,
            Writing(fixture.FileSystem, [0x01]), CancellationToken.None);

        var written = await fixture.FileSystem.File.ReadAllBytesAsync(
            "/data/proxies/ab/cd/thumbnail.jpg", CancellationToken.None);
        written.Should().HaveCount(1);
    }

    [Fact]
    public async Task WriteAsync_RegistersTheProxyOnTheContextAsync()
    {
        var fixture = new TestFixture();
        fixture.GuidFactory.NewGuid().Returns(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
        var context = MakeContext();

        await fixture.Build().WriteAsync(
            context, OwnerId, "ab/cd/thumbnail.jpg", ProxyType.Thumbnail,
            Writing(fixture.FileSystem, [0x01, 0x02, 0x03]), CancellationToken.None);

        var proxy = context.ProxyFiles().Should().ContainSingle().Subject;
        proxy.Id.Should().Be(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
        proxy.AssetId.Should().Be(OwnerId);
        proxy.ProxyPath.Should().Be("ab/cd/thumbnail.jpg");
        proxy.ProxyType.Should().Be(ProxyType.Thumbnail);
        proxy.SizeBytes.Should().Be(3);
        proxy.CreatedAt.Should().Be(fixture.Now);
    }

    [Fact]
    public async Task WriteAsync_ProducerThrows_PublishesNothingAsync()
    {
        var fixture = new TestFixture();
        var context = MakeContext();

        var act = () => fixture.Build().WriteAsync(
            context, OwnerId, "ab/cd/thumbnail.jpg", ProxyType.Thumbnail,
            async (temporaryPath, token) =>
            {
                await fixture.FileSystem.File.WriteAllBytesAsync(temporaryPath, [0x01], token);
                throw new InvalidOperationException("boom");
            },
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        fixture.FileSystem.FileExists("/data/proxies/ab/cd/thumbnail.jpg").Should().BeFalse();
        fixture.FileSystem.FileExists("/data/proxies/ab/cd/thumbnail.jpg.abababababababababababababababab.tmp").Should().BeFalse();
        context.ProxyFiles().Should().BeEmpty();
    }

    [Fact]
    public async Task WriteAsync_TemporaryFileCannotBeDeleted_StillPropagatesTheProducerExceptionAsync()
    {
        var fixture = new TestFixture
        {
            FileSystem = new DeleteFailingFileSystem("/data/proxies/ab/cd/thumbnail.jpg.abababababababababababababababab.tmp"),
        };

        var act = () => fixture.Build().WriteAsync(
            MakeContext(), OwnerId, "ab/cd/thumbnail.jpg", ProxyType.Thumbnail,
            async (temporaryPath, token) =>
            {
                await fixture.FileSystem.File.WriteAllBytesAsync(temporaryPath, [0x01], token);
                throw new InvalidOperationException("boom");
            },
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
    }
}
