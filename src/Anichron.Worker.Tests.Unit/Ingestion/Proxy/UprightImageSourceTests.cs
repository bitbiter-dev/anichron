using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Proxy;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class UprightImageSourceTests
{
    private static readonly byte[] PhotoBytes = [0x01, 0x02, 0x03];

    private static ProxyBound[] Bounds() => [new(ProxyEdge.ShortEdge, 300), new(ProxyEdge.LongEdge, 1920)];

    private readonly IUprightImageDecoder decoder = Substitute.For<IUprightImageDecoder>();
    private readonly IVideoFrameExtractor frameExtractor = Substitute.For<IVideoFrameExtractor>();
    private readonly MockFileSystem fileSystem = new(new Dictionary<string, MockFileData>
    {
        ["/data/originals/mira/photo.jpg"] = new MockFileData(PhotoBytes),
        ["/data/originals/mira/live.heic"] = new MockFileData(PhotoBytes),
    });

    private UprightImageSource Source() => new(decoder, frameExtractor, fileSystem);

    [Fact]
    public async Task LoadAsync_Photo_DecodesItsBytesWithTheBoundsAsync()
    {
        using var decoded = TestImages.Blank(3, 2);
        decoder.DecodeAsync(
                Arg.Is<byte[]>(b => b.SequenceEqual(PhotoBytes)),
                Arg.Is<IReadOnlyCollection<ProxyBound>>(b => b.SequenceEqual(Bounds())),
                Arg.Any<CancellationToken>())
            .Returns(decoded);

        var image = await Source().LoadAsync(
            new SingleFileItem("/data/originals/mira/photo.jpg", "photo.jpg", MediaType.Image),
            Bounds(),
            TestContext.Current.CancellationToken);

        image.Should().BeSameAs(decoded);
        await frameExtractor.DidNotReceiveWithAnyArgs().ExtractAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task LoadAsync_LivePhoto_DecodesThePhotoWithTheBoundsAsync()
    {
        using var decoded = TestImages.Blank(3, 2);
        decoder.DecodeAsync(
                Arg.Is<byte[]>(b => b.SequenceEqual(PhotoBytes)),
                Arg.Is<IReadOnlyCollection<ProxyBound>>(b => b.SequenceEqual(Bounds())),
                Arg.Any<CancellationToken>())
            .Returns(decoded);

        var image = await Source().LoadAsync(
            new LivePhotoPairItem("/data/originals/mira/live.heic", "live.heic", "/data/originals/mira/live.mov", "live.mov"),
            Bounds(),
            TestContext.Current.CancellationToken);

        image.Should().BeSameAs(decoded);
        await frameExtractor.DidNotReceiveWithAnyArgs().ExtractAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task LoadAsync_Video_ExtractsItsFrameWithoutReadingTheFileAsync()
    {
        using var frame = TestImages.Blank(3, 2);
        frameExtractor.ExtractAsync("/data/originals/mira/clip.mov", Arg.Any<CancellationToken>()).Returns(frame);

        var image = await Source().LoadAsync(
            new SingleFileItem("/data/originals/mira/clip.mov", "clip.mov", MediaType.Video),
            Bounds(),
            TestContext.Current.CancellationToken);

        image.Should().BeSameAs(frame);
        await decoder.DidNotReceiveWithAnyArgs().DecodeAsync(default!, default!, TestContext.Current.CancellationToken);
    }
}
