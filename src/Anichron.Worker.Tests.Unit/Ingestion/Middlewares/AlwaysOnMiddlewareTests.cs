using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Worker.Files;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Microsoft.Extensions.Logging.Testing;
using NodaTime;
using System.IO.Abstractions;

namespace Anichron.Worker.Tests.Unit.Ingestion.Middlewares;

public sealed class AlwaysOnMiddlewareTests
{
    public static TheoryData<string> Names => ["Classification", "ContentHashing", "ImageProxy", "Logging", "Persistence"];

    private static IIngestionMiddleware Create(string name)
    {
        var fileSystem = Substitute.For<IFileSystem>();
        var repository = Substitute.For<IMediaAssetRepository>();
        var saver = new IngestionSaver(Substitute.For<IUnitOfWork>(), repository, new Arrival(Substitute.For<IClock>()));
        return name switch
        {
            "Classification" => new ClassificationMiddleware(
                new IngestionClassifier(repository, Substitute.For<IOriginalFiles>()),
                new LivePhotoPairer(null!, null!, new FakeLogger<LivePhotoPairer>()),
                new KnownFileReconciler(
                    new SeenInStorage(Substitute.For<IClock>(), fileSystem), repository,
                    new StoredContent(repository, Substitute.For<IBurstRepository>(), new SeenInStorage(Substitute.For<IClock>(), fileSystem), new FakeLogger<StoredContent>()), Substitute.For<IGuidFactory>(),
                    null!, new FakeLogger<KnownFileReconciler>()),
                saver,
                new FakeLogger<ClassificationMiddleware>()),
            "ContentHashing" => new ContentHashingMiddleware(),
            "ImageProxy" => new ImageProxyMiddleware(
                [], null!, null!, null!, null!, fileSystem, new FakeLogger<ImageProxyMiddleware>()),
            "Logging" => new LoggingMiddleware(new FakeLogger<LoggingMiddleware>()),
            "Persistence" => new PersistenceMiddleware([], saver, new FakeLogger<PersistenceMiddleware>()),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void CanInvoke_IsTrueForEveryItem(string name)
        => Create(name).CanInvoke(null!).Should().BeTrue();
}
