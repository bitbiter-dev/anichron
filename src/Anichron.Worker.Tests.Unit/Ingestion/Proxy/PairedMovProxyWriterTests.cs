using Anichron.Core;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NodaTime;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class PairedMovProxyWriterTests
{
    private static readonly Guid ConfigId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid MovId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    private sealed class TestFixture
    {
        public IVideoProxyGenerator Generator { get; } = Substitute.For<IVideoProxyGenerator>();
        public IMediaAssetRepository Repository { get; } = Substitute.For<IMediaAssetRepository>();
        public IProxyDirectoryStrategy DirectoryStrategy { get; } = Substitute.For<IProxyDirectoryStrategy>();
        public MockFileSystem FileSystem { get; } = new();
        public List<VideoInput> TranscodedSources { get; } = [];

        public TestFixture()
        {
            Generator.FileName.Returns("video.mp4");
            Generator.ProxyType.Returns(ProxyType.WebVideo);
            DirectoryStrategy.GetDirectory(ConfigId, "cafebabe").Returns("ca/mov");
            DirectoryStrategy.GetDirectory(ConfigId, "0ldm0v").Returns("0l/old");
            Generator.TranscodeAsync(Arg.Any<VideoInput>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(callInfo =>
                {
                    TranscodedSources.Add(callInfo.ArgAt<VideoInput>(0));
                    return FileSystem.File.WriteAllBytesAsync(callInfo.ArgAt<string>(1), [0xAA, 0xBB]);
                });
        }

        public PairedMovProxyWriter Build()
            => new([Generator],
                   DirectoryStrategy,
                   new ProxyStagingWriter(
                       FileSystem,
                       Substitute.For<IClock>(),
                       Substitute.For<IGuidFactory>(),
                       Substitute.For<ILogger<ProxyStagingWriter>>()),
                   Repository,
                   new ProxyAdmission(Options.Create(new WorkerSettings())),
                   Substitute.For<ILogger<PairedMovProxyWriter>>());
    }

    private static IngestionContext MakePairContext(ProxySpace? space = null)
    {
        var item = new LivePhotoPairItem("/data/originals/mira/photo.heic", "photo.heic", "/data/originals/mira/photo.mov", "photo.mov");
        return new()
        {
            Item = item,
            Config = new UserStorageConfig { Id = ConfigId, RootPath = "/data/originals/mira" },
            AttemptId = Guid.NewGuid(),
            Space = space ?? ProxySpaces.Roomy(),
            AssetId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"),
            ContentHash = "deadbeef",
            SecondaryHash = "cafebabe",
            Original = FakeOriginalFiles.PrimaryOf(item),
            Secondary = new(item.SecondaryFile!, FakeOriginalFiles.Held(
                new MockFileSystem(new Dictionary<string, MockFileData> { ["/data/originals/mira/photo.mov"] = new([0x00]) }),
                "/data/originals/mira/photo.mov")),
        };
    }

    private static MediaAsset Mov(params ProxyType[] existing) => new()
    {
        Id = MovId,
        ContentHash = "cafebabe",
        MediaType = MediaType.Video,
        ProxyFiles = [.. existing.Select(type => new ProxyFile { AssetId = MovId, ProxyType = type })],
    };

    // The held video is one unreadable byte, so its estimate is its size: 1 byte.
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task WriteMissingAsync_VideoThatDoesNotFit_WaitsBeforeItTranscodesAsync(long free, bool fits)
    {
        var fixture = new TestFixture();
        var space = new ProxySpace(() => new ProxyDiskSpace(free, 0));

        var write = () => fixture.Build().WriteMissingAsync(MakePairContext(space), Mov(), CancellationToken.None);

        if (fits)
            await write.Should().NotThrowAsync();
        else
            await write.Should().ThrowAsync<WaitingForSpaceException>();
        fixture.TranscodedSources.Should().HaveCount(fits ? 1 : 0);
    }

    [Fact]
    public async Task WriteForNewContentAsync_VideoThatDoesNotFit_WaitsBeforeItTranscodesAsync()
    {
        var fixture = new TestFixture();
        var space = new ProxySpace(() => new ProxyDiskSpace(1, 0));

        var write = () => fixture.Build().WriteForNewContentAsync(MakePairContext(space), Mov(), CancellationToken.None);

        await write.Should().ThrowAsync<WaitingForSpaceException>();
        fixture.TranscodedSources.Should().BeEmpty();
    }

    [Fact]
    public async Task WriteMissingAsync_VideoAlreadyAdmitted_IsNotMeasuredAgainAsync()
    {
        var fixture = new TestFixture();
        var measured = 0;
        var space = new ProxySpace(() => new ProxyDiskSpace(++measured == 1 ? 2 : 0, 0));
        var context = MakePairContext(space);
        space.Admit(context.AttemptId, ProxyPart.Video, 1);

        await fixture.Build().WriteMissingAsync(context, Mov(), CancellationToken.None);

        fixture.TranscodedSources.Should().ContainSingle();
    }

    [Fact]
    public async Task WriteMissingAsync_MovWithoutVideoProxy_TranscodesTheMovIntoItsOwnDirectoryAsync()
    {
        var fixture = new TestFixture();

        var wrote = await fixture.Build().WriteMissingAsync(MakePairContext(), Mov(), CancellationToken.None);

        wrote.Should().BeTrue();
        fixture.TranscodedSources.Should().Equal(new VideoInput("/proc/held/data/originals/mira/photo.mov", "mov"));
        fixture.FileSystem.FileExists("/data/proxies/ca/mov/video.mp4").Should().BeTrue();
    }

    [Fact]
    public async Task WriteMissingAsync_MovWithoutVideoProxy_AddsARowOwnedByTheMovAsync()
    {
        var fixture = new TestFixture();
        var context = MakePairContext();
        var added = new List<ProxyFile>();
        fixture.Repository.When(r => r.AddProxyFiles(Arg.Any<IEnumerable<ProxyFile>>())).Do(call => added.AddRange(call.Arg<IEnumerable<ProxyFile>>()));

        await fixture.Build().WriteMissingAsync(context, Mov(), CancellationToken.None);

        var row = added.Should().ContainSingle().Which;
        row.AssetId.Should().Be(MovId);
        row.ProxyType.Should().Be(ProxyType.WebVideo);
        row.ProxyPath.Should().Be("ca/mov/video.mp4");
        context.ProxyFiles().Should().ContainSingle().Which.Should().BeSameAs(row);
    }

    [Fact]
    public async Task WriteMissingAsync_LeavesTheHeicsOwnProxiesToTheHeicAsync()
    {
        var fixture = new TestFixture();
        var context = MakePairContext();
        context.AddProxyFile(new ProxyFile { AssetId = context.AssetId, ProxyType = ProxyType.Thumbnail });

        await fixture.Build().WriteMissingAsync(context, Mov(), CancellationToken.None);

        fixture.Repository.Received(1).AddProxyFiles(Arg.Is<IEnumerable<ProxyFile>>(rows => rows.Count() == 1 && rows.All(p => p.AssetId == MovId)));
        fixture.Repository.DidNotReceive().AddProxyFiles(Arg.Is<IEnumerable<ProxyFile>>(rows => rows.Any(p => p.AssetId == context.AssetId)));
    }

    [Fact]
    public async Task WriteMissingAsync_MovThatAlreadyHasItsVideoProxy_TranscodesNothingAsync()
    {
        var fixture = new TestFixture();
        var context = MakePairContext();

        var wrote = await fixture.Build().WriteMissingAsync(context, Mov(ProxyType.WebVideo), CancellationToken.None);

        wrote.Should().BeFalse();
        fixture.TranscodedSources.Should().BeEmpty();
        fixture.Repository.DidNotReceive().AddProxyFiles(Arg.Any<IEnumerable<ProxyFile>>());
        context.ProxyFiles().Should().BeEmpty();
    }

    [Fact]
    public async Task WriteMissingAsync_MovWithOnlyOtherProxyTypes_StillGetsItsVideoProxyAsync()
    {
        var fixture = new TestFixture();

        var wrote = await fixture.Build().WriteMissingAsync(
            MakePairContext(), Mov(ProxyType.Thumbnail), CancellationToken.None);

        wrote.Should().BeTrue();
        fixture.TranscodedSources.Should().ContainSingle();
    }

    [Fact]
    public async Task WriteMissingAsync_VideoProxyThisAttemptAlreadyWroteForTheMov_TranscodesNothingAsync()
    {
        var fixture = new TestFixture();
        var context = MakePairContext();
        context.AddProxyFile(new ProxyFile { AssetId = MovId, ProxyType = ProxyType.WebVideo });

        var wrote = await fixture.Build().WriteMissingAsync(context, Mov(), CancellationToken.None);

        wrote.Should().BeFalse();
        fixture.TranscodedSources.Should().BeEmpty();
    }

    [Fact]
    public async Task WriteForNewContentAsync_TranscodesIntoTheNewContentsDirectoryEvenWithAVideoProxyAsync()
    {
        var fixture = new TestFixture();
        var context = MakePairContext();
        var mov = Mov(ProxyType.WebVideo);
        mov.ContentHash = "0ldm0v";

        var written = await fixture.Build().WriteForNewContentAsync(context, mov, CancellationToken.None);

        fixture.TranscodedSources.Should().Equal(new VideoInput("/proc/held/data/originals/mira/photo.mov", "mov"));
        fixture.FileSystem.FileExists("/data/proxies/ca/mov/video.mp4").Should().BeTrue();
        fixture.FileSystem.FileExists("/data/proxies/0l/old/video.mp4").Should().BeFalse();
        var proxy = written.Should().ContainSingle().Which;
        proxy.Should().BeEquivalentTo(new { AssetId = MovId, ProxyType = ProxyType.WebVideo, ProxyPath = "ca/mov/video.mp4" });
        context.ProxyFiles().Should().ContainSingle().Which.Should().BeSameAs(proxy);
        fixture.Repository.DidNotReceive().AddProxyFiles(Arg.Any<IEnumerable<ProxyFile>>());
    }

    [Fact]
    public async Task WriteForNewContentAsync_ReturnsOnlyTheMovsProxiesAsync()
    {
        var fixture = new TestFixture();
        var context = MakePairContext();
        context.AddProxyFile(new ProxyFile { AssetId = context.AssetId, ProxyType = ProxyType.Thumbnail });

        var written = await fixture.Build().WriteForNewContentAsync(context, Mov(), CancellationToken.None);

        written.Should().ContainSingle().Which.AssetId.Should().Be(MovId);
    }
}
