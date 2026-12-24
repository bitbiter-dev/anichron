using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Domain;
using Anichron.Testing.Time;
using Anichron.Worker.Bursts;
using Anichron.Worker.Crawling;
using Anichron.Worker.Files;
using Anichron.Worker.Infrastructure;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Proxy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Testing;
using Npgsql;
using NSubstitute;
using System.IO.Hashing;

namespace Anichron.Tests.Integration.Originals;

public sealed class SwappedOriginalTests(PostgresServer server) : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly Libraries libraries = new();
    private readonly SwappingOriginals originals = new(new ProcOriginalFiles());
    private readonly Guid configId = Guid.NewGuid();
    private string connectionString = string.Empty;

    public void Dispose() => libraries.Dispose();

    private static string HashOf(byte[] bytes) => Convert.ToHexStringLower(XxHash64.Hash(bytes));

    private string Photo => Path.Combine(libraries.Mira, "photo.jpg");

    private string AlicesPhoto => Path.Combine(libraries.Alice, "secret.jpg");

    private async Task SeedAsync()
    {
        Libraries.Write(libraries.Mira, "photo.jpg", Libraries.MirasBytes);
        Libraries.Write(libraries.Alice, "secret.jpg", Libraries.AlicesBytes);
        connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        var user = Guid.NewGuid();
        await using var db = PostgresServer.Context(connectionString);
        db.Users.Add(TestUsers.New(id: user, username: "mira", email: "mira@example.com", passwordHash: "hash"));
        db.StorageConfigs.Add(new UserStorageConfig { Id = configId, UserId = user, RootPath = libraries.Mira });
        await db.SaveChangesAsync(Ct);
    }

    private ServiceProvider Services()
    {
        var database = new NpgsqlConnectionStringBuilder(connectionString);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["POSTGRES_CONNECTION:HOST"] = database.Host,
            ["POSTGRES_CONNECTION:PORT"] = $"{database.Port}",
            ["POSTGRES_CONNECTION:DBNAME"] = database.Database,
            ["POSTGRES_CONNECTION:USER"] = database.Username,
            ["POSTGRES_CONNECTION:PASSWORD"] = database.Password,
            ["Worker:MaxConcurrentFiles"] = "1",
        }).Build();
        var services = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(configuration);
        services.AddWorkerCoreServices().AddWorkerDataServices(configuration).AddIngestionServices();
        services.RemoveAll<IOriginalFiles>();
        services.AddSingleton<IOriginalFiles>(originals);
        foreach (var proxies in services.Where(s => s.ImplementationType == typeof(ProxySpaceMiddleware) || s.ImplementationType == typeof(ImageProxyMiddleware) || s.ImplementationType == typeof(VideoProxyMiddleware)).ToArray())
            services.Remove(proxies);
        services.AddScoped<CrawlHandler>();
        return services.BuildServiceProvider();
    }

    private async Task<CrawlResult> CrawlAsync()
    {
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<CrawlHandler>()
            .RunAsync(new CrawlPayload(configId), new WorkRun(Guid.NewGuid(), Substitute.For<IWorkProgress>()), Ct))!;
    }

    private async Task<List<MediaAsset>> AssetsAsync()
    {
        await using var db = PostgresServer.Context(connectionString);
        return await db.MediaAssets.IgnoreQueryFilters().ToListAsync(Ct);
    }

    private async Task<List<IngestionFailure>> FailuresAsync()
    {
        await using var db = PostgresServer.Context(connectionString);
        return await db.IngestionFailures.ToListAsync(Ct);
    }

    [LinuxFact]
    public async Task Crawl_FileSwappedForALinkBeforeTheWalkOpensIt_IsSkippedAsALinkAndNeverFoundAsync()
    {
        await SeedAsync();
        originals.Swap = (Photo, 1, false, AlicesPhoto);

        var result = await CrawlAsync();

        (result.Found, result.SkippedLinks).Should().Be((0, 1));
        (await AssetsAsync()).Should().BeEmpty();
        (await FailuresAsync()).Should().BeEmpty();
    }

    [LinuxFact]
    public async Task Crawl_FileSwappedForALinkAfterTheWalkFoundIt_FailsAsRefusedAndKeepsItsRowAsync()
    {
        await SeedAsync();
        await CrawlAsync();
        originals.Swap = (Photo, 4, false, AlicesPhoto);

        var result = await CrawlAsync();

        (result.Found, result.Failed).Should().Be((1, 1));
        (await AssetsAsync()).Should().ContainSingle().Which.Should().Match<MediaAsset>(a =>
            a.FilePath == "photo.jpg" && a.ContentHash == HashOf(Libraries.MirasBytes) && !a.IsSoftDeleted);
        (await FailuresAsync()).Should().ContainSingle().Which.Reason.Should().StartWith("RefusedOriginalException: photo.jpg ");
    }

    [LinuxFact]
    public async Task Crawl_FileSwappedForALinkAfterItsReadOpensIt_IngestsTheBytesItHeldAsync()
    {
        await SeedAsync();
        originals.Swap = (Photo, 2, true, AlicesPhoto);

        var result = await CrawlAsync();

        (result.Found, result.Ingested).Should().Be((1, 1));
        (await AssetsAsync()).Should().ContainSingle().Which.ContentHash.Should().Be(HashOf(Libraries.MirasBytes));
        (await File.ReadAllBytesAsync(Photo, Ct)).Should().Equal(Libraries.AlicesBytes);
    }

    [LinuxFact]
    public async Task Crawl_NamedPipeInTheLibrary_IsSkippedAndTheRestIngestedAsync()
    {
        await SeedAsync();
        (await new SystemProcessLauncher().RunAsync("mkfifo", [Path.Combine(libraries.Mira, "pipe.mov")], Ct)).ExitCode.Should().Be(0);

        var result = await CrawlAsync().WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        (result.Found, result.Ingested, result.SkippedLinks).Should().Be((1, 1, 1));
    }

    [LinuxFact]
    public async Task Crawl_RootReplacedByALink_FailsAndSoftDeletesNothingAsync()
    {
        await SeedAsync();
        await CrawlAsync();
        Directory.Move(libraries.Mira, $"{libraries.Mira}-real");
        Directory.CreateSymbolicLink(libraries.Mira, $"{libraries.Mira}-real");

        var act = CrawlAsync;

        await act.Should().ThrowAsync<IOException>().WithMessage($"*reached through the link {libraries.Mira}:*");
        (await AssetsAsync()).Should().ContainSingle().Which.IsSoftDeleted.Should().BeFalse();
    }

    [LinuxFact]
    public async Task Crawl_RootsParentReplacedByALink_FailsAndSoftDeletesNothingAsync()
    {
        await SeedAsync();
        await CrawlAsync();
        Directory.Move(libraries.Originals, $"{libraries.Originals}-real");
        Directory.CreateSymbolicLink(libraries.Originals, $"{libraries.Originals}-real");

        var act = CrawlAsync;

        await act.Should().ThrowAsync<IOException>().WithMessage($"*reached through the link {libraries.Originals}:*");
        (await AssetsAsync()).Should().ContainSingle().Which.IsSoftDeleted.Should().BeFalse();
    }

    [LinuxFact]
    public void BurstRead_StoredPathWhoseFolderBecameALink_IsRefusedWithAWarning()
    {
        Libraries.Write(libraries.Mira, "2024/a.jpg", Libraries.MirasBytes);
        Libraries.Write(libraries.Alice, "2024/a.jpg", Libraries.AlicesBytes);
        Libraries.SwapForLink(Path.Combine(libraries.Mira, "2024"), Path.Combine(libraries.Alice, "2024"));
        var logger = new FakeLogger<OriginalPhotoReader>();

        var facts = new OriginalPhotoReader(new ProcOriginalFiles(), logger).Read(libraries.Mira, "2024/a.jpg");

        facts.Should().Be(OriginalPhotoFacts.Unknown);
        logger.Collector.GetSnapshot().Should().ContainSingle().Which.Message.Should().Be(
            $"Skipping {Path.Combine(libraries.Mira, "2024/a.jpg")} for burst detection: it is a link, sits behind one, or is not a regular file.");
    }
}
