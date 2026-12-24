using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using Microsoft.Extensions.Logging.Testing;
using NodaTime;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Middlewares;

internal sealed class ClassificationFixture
{
    public static readonly Guid ConfigId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Instant FirstSeen = Instant.FromUtc(2025, 1, 1, 0, 0, 0);
    public static readonly Instant Now = Instant.FromUtc(2026, 5, 19, 10, 0, 0);

    public IMediaAssetRepository Repository { get; } = Substitute.For<IMediaAssetRepository>();
    public IBurstRepository Bursts { get; } = Substitute.For<IBurstRepository>();
    public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
    public MockFileSystem FileSystem { get; } = new();
    public IClock Clock { get; } = Substitute.For<IClock>();
    public IGuidFactory GuidFactory { get; } = Substitute.For<IGuidFactory>();
    public IVideoProxyGenerator MovGenerator { get; } = Substitute.For<IVideoProxyGenerator>();
    public FakeLogger<KnownFileReconciler> Logger { get; } = new();
    public FakeLogger<ClassificationMiddleware> MiddlewareLogger { get; } = new();
    public FakeLogger<PairedMovResolver> ResolverLogger { get; } = new();
    public List<ProxyFile> AddedProxies { get; } = [];

    public ClassificationFixture()
    {
        Clock.GetCurrentInstant().Returns(Now);
        UnitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<Task>>()());
        Store();
    }

    public void Store(params MediaAsset[] rows)
    {
        Repository.FindByHashesOrPathsAsync(
                ConfigId, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(rows);
        var storedPointers = rows.Where(row => row.PairedAssetId is not null).ToLookup(row => row.PairedAssetId!.Value);
        Repository.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => rows.FirstOrDefault(row => row.Id == call.Arg<Guid>()));
        Repository.FindPhotosOfAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => [.. storedPointers[call.Arg<Guid>()]]);
    }

    public ClassificationMiddleware Build()
    {
        MovGenerator.FileName.Returns("video.mp4");
        MovGenerator.ProxyType.Returns(ProxyType.WebVideo);
        MovGenerator.TranscodeAsync(Arg.Any<VideoInput>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => FileSystem.File.WriteAllBytesAsync(call.ArgAt<string>(1), [0x01]));
        Repository.When(r => r.AddProxyFiles(Arg.Any<IEnumerable<ProxyFile>>())).Do(call => AddedProxies.AddRange(call.Arg<IEnumerable<ProxyFile>>()));

        var saver = new IngestionSaver(UnitOfWork, Repository, new Arrival(Clock));
        var stagingWriter = new ProxyStagingWriter(FileSystem, Clock, GuidFactory, new FakeLogger<ProxyStagingWriter>());
        var movProxyWriter = new PairedMovProxyWriter(
            [MovGenerator], new TwoLevelHexShardStrategy(), stagingWriter, Repository, ProxySpaces.Admission(), new FakeLogger<PairedMovProxyWriter>());
        var pairer = new LivePhotoPairer(
            new PairedMovResolver(Repository, StoredContent(), Seen(), GuidFactory, ResolverLogger), movProxyWriter, new FakeLogger<LivePhotoPairer>());
        return new(
            new IngestionClassifier(Repository, new FakeOriginalFiles(FileSystem)),
            pairer,
            new KnownFileReconciler(
                Seen(), Repository, StoredContent(), GuidFactory, movProxyWriter, Logger),
            saver,
            MiddlewareLogger);
    }

    private StoredContent StoredContent() => new(Repository, Bursts, Seen(), new FakeLogger<StoredContent>());

    private SeenInStorage Seen() => new(Clock, FileSystem);

    public Task DidNotTranscodeAsync()
        => MovGenerator.DidNotReceive().TranscodeAsync(Arg.Any<VideoInput>(), Arg.Any<string>(), Arg.Any<CancellationToken>());

    public static IngestionContext Single(string relativePath = "photo.jpg", IFileSystem? files = null) => new()
    {
        Item = new SingleFileItem($"/abs/{relativePath}", relativePath, MediaType.Image),
        Config = new UserStorageConfig { Id = ConfigId, UserId = Guid.NewGuid(), RootPath = "/abs" },
        AttemptId = Guid.NewGuid(),
        Space = ProxySpaces.Roomy(),
        ContentHash = "abc123",
        Original = FakeOriginalFiles.AsFound(files ?? new MockFileSystem(), $"/abs/{relativePath}"),
    };

    public static IngestionContext Pair(string heicPath = "photo.heic", string movPath = "photo.mov", IFileSystem? files = null)
    {
        var item = new LivePhotoPairItem($"/abs/{heicPath}", heicPath, $"/abs/{movPath}", movPath);
        return new()
        {
            Item = item,
            Config = new UserStorageConfig { Id = ConfigId, UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            ContentHash = "abc123",
            SecondaryHash = "cafebabe",
            Original = FakeOriginalFiles.PrimaryOf(item, files),
            Secondary = FakeOriginalFiles.SecondaryOf(item, files),
        };
    }

    public static MediaAsset LivePhotoVideo(MediaAsset row)
    {
        row.IsLivePhotoVideo = true;
        return row;
    }

    public static Task NoOpNextAsync(IngestionContext ctx, CancellationToken ct)
    {
        _ = (ctx, ct);
        return Task.CompletedTask;
    }
}
