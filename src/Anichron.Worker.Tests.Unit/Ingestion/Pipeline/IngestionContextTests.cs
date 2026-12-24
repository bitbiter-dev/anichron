using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Pipeline;

public sealed class IngestionContextTests
{
    [Theory]
    [InlineData("live.heic", false)]
    [InlineData("live.mov", true)]
    public void OriginalAt_PathOfTheItem_IsTheHeldFileAtThatPath(string relativePath, bool video)
    {
        var files = new MockFileSystem();
        var item = new LivePhotoPairItem("/abs/live.heic", "live.heic", "/abs/live.mov", "live.mov");
        var context = IngestionContexts.Of(
            item,
            files: files);

        context.OriginalAt(relativePath).Should().BeSameAs(video ? context.Secondary!.Original : context.Original);
    }

    [Theory]
    [InlineData("elsewhere.heic")]
    [InlineData("/abs/live.heic")]
    public void OriginalAt_APathTheItemHoldsNoFileAt_IsRefused(string relativePath)
    {
        var context = IngestionContexts.Of(new LivePhotoPairItem("/abs/live.heic", "live.heic", "/abs/live.mov", "live.mov"));

        var act = () => context.OriginalAt(relativePath);

        act.Should().Throw<ArgumentException>()
            .WithMessage($"The item live.heic holds no file at {relativePath}.*").WithParameterName(nameof(relativePath));
    }

    [Fact]
    public void OriginalAt_TheVideoOfASingleFile_IsRefused()
    {
        var context = IngestionContexts.Of(new SingleFileItem("/abs/live.heic", "live.heic", MediaType.Image));

        context.Invoking(c => c.OriginalAt("live.mov")).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ProxyFiles_DefaultsToEmptyList()
    {
        var context = IngestionContexts.Of(
            new SingleFileItem("/abs/file.jpg", "file.jpg", MediaType.Image),
            assetId: Guid.NewGuid());
        context.ProxyFiles().Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void Asset_CanBeSetAndRead()
    {
        var context = IngestionContexts.Of(
            new SingleFileItem("/abs/file.jpg", "file.jpg", MediaType.Image),
            assetId: Guid.NewGuid());
        var asset = new MediaAsset();
        context.Asset = asset;
        context.Asset.Should().BeSameAs(asset);
    }

    [Fact]
    public void ReleaseProxyFiles_DropsOnlyThatOwnersRegistrations()
    {
        var context = IngestionContexts.Of(
            new SingleFileItem("/abs/file.jpg", "file.jpg", MediaType.Image),
            assetId: Guid.NewGuid());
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
        var context = IngestionContexts.Of(
            new SingleFileItem("/abs/file.jpg", "file.jpg", MediaType.Image),
            assetId: Guid.NewGuid());
        var movId = Guid.NewGuid();
        var mov = new ProxyFile { AssetId = movId, ProxyType = ProxyType.WebVideo };
        context.AddProxyFile(new ProxyFile { AssetId = context.AssetId, ProxyType = ProxyType.Thumbnail });
        context.AddProxyFile(mov);

        context.ProxyFilesOf(movId).Should().ContainSingle().Which.Should().BeSameAs(mov);
    }
}
