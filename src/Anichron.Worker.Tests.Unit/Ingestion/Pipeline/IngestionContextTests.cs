using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Pipeline;

public sealed class IngestionContextTests
{
    [Theory]
    [InlineData("live.heic", false)]
    [InlineData("live.mov", true)]
    [InlineData("elsewhere.heic", false)]
    public void OriginalAt_PathOfTheItem_IsTheHeldFileAtThatPath(string relativePath, bool video)
    {
        var files = new MockFileSystem();
        var item = new LivePhotoPairItem("/abs/live.heic", "live.heic", "/abs/live.mov", "live.mov");
        var context = new IngestionContext
        {
            Item = item,
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.PrimaryOf(item, files),
            Secondary = FakeOriginalFiles.SecondaryOf(item, files),
        };

        context.OriginalAt(relativePath).Should().BeSameAs(video ? context.Secondary!.Original : context.Original);
    }

    [Fact]
    public void ProxyFiles_DefaultsToEmptyList()
    {
        var context = new IngestionContext
        {
            Item = new SingleFileItem("/abs/file.jpg", "file.jpg", MediaType.Image),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.AsFound(new MockFileSystem(), "/abs/file.jpg"),
            AssetId = Guid.NewGuid(),
        };
        context.ProxyFiles().Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void Asset_CanBeSetAndRead()
    {
        var context = new IngestionContext
        {
            Item = new SingleFileItem("/abs/file.jpg", "file.jpg", MediaType.Image),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.AsFound(new MockFileSystem(), "/abs/file.jpg"),
            AssetId = Guid.NewGuid(),
        };
        var asset = new MediaAsset();
        context.Asset = asset;
        context.Asset.Should().BeSameAs(asset);
    }

    [Fact]
    public void ReleaseProxyFiles_DropsOnlyThatOwnersRegistrations()
    {
        var context = new IngestionContext
        {
            Item = new SingleFileItem("/abs/file.jpg", "file.jpg", MediaType.Image),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.AsFound(new MockFileSystem(), "/abs/file.jpg"),
            AssetId = Guid.NewGuid(),
        };
        var movId = Guid.NewGuid();
        var own = new ProxyFile { AssetId = context.AssetId, ProxyType = ProxyType.Thumbnail };
        context.AddProxyFile(own);
        context.AddProxyFile(new ProxyFile { AssetId = movId, ProxyType = ProxyType.WebVideo });

        context.ReleaseProxyFiles(movId);

        context.ProxyFiles().Should().ContainSingle().Which.Should().BeSameAs(own);
    }

    [Fact]
    public void ProxyFilesOf_ReturnsOnlyThatOwnersRegistrations()
    {
        var context = new IngestionContext
        {
            Item = new SingleFileItem("/abs/file.jpg", "file.jpg", MediaType.Image),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.AsFound(new MockFileSystem(), "/abs/file.jpg"),
            AssetId = Guid.NewGuid(),
        };
        var movId = Guid.NewGuid();
        var mov = new ProxyFile { AssetId = movId, ProxyType = ProxyType.WebVideo };
        context.AddProxyFile(new ProxyFile { AssetId = context.AssetId, ProxyType = ProxyType.Thumbnail });
        context.AddProxyFile(mov);

        context.ProxyFilesOf(movId).Should().ContainSingle().Which.Should().BeSameAs(mov);
    }
}
