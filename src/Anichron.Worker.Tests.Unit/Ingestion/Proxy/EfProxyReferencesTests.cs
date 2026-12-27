using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Worker.Ingestion.Proxy;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class EfProxyReferencesTests : IAsyncDisposable
{
    private readonly AnichronDbContext db = AnichronDbContexts.InMemory(freshModel: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync() => await db.DisposeAsync();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IsReferencedAsync_OnlyAPathOfARow_IsReferencedAsync(bool softDeleted)
    {
        var asset = new MediaAsset
        {
            Id = Guid.NewGuid(),
            StorageConfigId = Guid.NewGuid(),
            FilePath = "a.jpg",
            FileName = "a.jpg",
            ContentHash = "a",
            IsSoftDeleted = softDeleted,
        };
        db.MediaAssets.Add(asset);
        db.ProxyFiles.Add(new ProxyFile { Id = Guid.NewGuid(), AssetId = asset.Id, ProxyPath = "ab/x/thumbnail.jpg" });
        await db.SaveChangesAsync(Ct);
        var references = new EfProxyReferences(db);

        (await references.IsReferencedAsync("ab/x/thumbnail.jpg", Ct), await references.IsReferencedAsync("ab/x/preview.jpg", Ct))
            .Should().Be((true, false));
    }
}
