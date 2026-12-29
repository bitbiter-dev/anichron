using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Anichron.Worker.Tests.Unit.Files;
using Microsoft.Extensions.Options;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Middlewares;

public sealed class ProxySpaceMiddlewareTests
{
    private const string Root = "/data/originals/mira";

    // 4 s of exif-portrait.mov at 2000 + 128 kbps, ffmpeg's k being 1000: 4 * 2128 * 1000 / 8.
    private const long FourSecondsOfVideo = 1_064_000;

    // An hour at 2000 + 128 kbps: 3600 * 2128 * 1000 / 8.
    private const long AnHourOfVideo = 957_600_000;

    // An hour at 2,000,000 + 128 kbps: 3600 * 2,000,128 * 1000 / 8, past what an int holds before the division.
    private const long AnHourAtTwoGigabits = 900_057_600_000;

    private static ProxySpaceMiddleware Middleware(int videoBitrateKbps = 2000)
        => new(new ProxyAdmission(Options.Create(new WorkerSettings { VideoBitrateKbps = videoBitrateKbps })));

    private static ProxySpace SpaceWithFree(long free) => new(() => new ProxyDiskSpace(free, 0));

    private static IngestionContext Single(
        MediaType type, ProxySpace space, int? duration = null, int originalBytes = 1, FileOutcome outcome = FileOutcome.New)
    {
        var path = $"{Root}/clip.{(type == MediaType.Video ? "mp4" : "jpg")}";
        return new()
        {
            Item = new SingleFileItem(path, Path.GetFileName(path), type),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), RootPath = Root },
            AttemptId = Guid.NewGuid(),
            Space = space,
            Original = FakeOriginalFiles.Held(
                new MockFileSystem(new Dictionary<string, MockFileData> { [path] = new(new byte[originalBytes]) }), path),
            Classification = new(new FileClassification(outcome, null), null, PairingAction.None),
            Extracted = new ExtractedMedia(null, MediaDescription.Unknown with { DurationInSeconds = duration }),
        };
    }

    private static IngestionContext Pair(ProxySpace space, FileOutcome secondaryOutcome, byte[]? video = null)
    {
        var item = new LivePhotoPairItem($"{Root}/photo.heic", "photo.heic", $"{Root}/photo.mov", "photo.mov");
        var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            [$"{Root}/photo.heic"] = new([0x00]),
            [$"{Root}/photo.mov"] = new(video ?? EmbeddedFixtures.Read("exif-portrait.mov")),
        });
        return new()
        {
            Item = item,
            Config = new UserStorageConfig { Id = Guid.NewGuid(), RootPath = Root },
            AttemptId = Guid.NewGuid(),
            Space = space,
            Original = FakeOriginalFiles.PrimaryOf(item, fileSystem),
            Secondary = FakeOriginalFiles.SecondaryOf(item, fileSystem),
            Classification = new(
                new FileClassification(FileOutcome.New, null),
                new FileClassification(secondaryOutcome, new MediaAsset()),
                PairingAction.None),
            Extracted = new ExtractedMedia(null, MediaDescription.Unknown),
        };
    }

    private static async Task<bool> PassesAsync(IngestionContext context, ProxySpaceMiddleware? middleware = null)
    {
        var passed = false;
        try
        {
            await (middleware ?? Middleware()).InvokeAsync(context, (_, _) =>
            {
                passed = true;
                return Task.CompletedTask;
            }, CancellationToken.None);
        }
        catch (WaitingForSpaceException)
        {
            return false;
        }

        return passed;
    }

    [Fact]
    public void Order_IsAfterMetadataAndBeforeTheFirstDecode()
        => Middleware().Order.Should().BeGreaterThan(IngestionOrder.MetadataExtraction).And.BeLessThan(IngestionOrder.ImageProxy);

    [Theory]
    [InlineData("New", true)]
    [InlineData("ContentChanged", true)]
    [InlineData("AutoRestoredContentChanged", true)]
    [InlineData("Unchanged", false)]
    [InlineData("Moved", false)]
    [InlineData("AutoRestored", false)]
    public void CanInvoke_OnlyWhenTheItemNeedsNewProxies(string outcome, bool invokes)
        => Middleware().CanInvoke(Single(MediaType.Image, SpaceWithFree(1), outcome: Enum.Parse<FileOutcome>(outcome))).Should().Be(invokes);

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task InvokeAsync_Photo_WaitsOnlyWhenTheDiskIsShortOfSpaceAsync(long free, bool passes)
        => (await PassesAsync(Single(MediaType.Image, SpaceWithFree(free)))).Should().Be(passes);

    [Theory]
    [InlineData(AnHourOfVideo + 1, true)]
    [InlineData(AnHourOfVideo, false)]
    public async Task InvokeAsync_Video_WaitsUnlessItsLengthAtTheProxyBitrateFitsAsync(long free, bool passes)
        => (await PassesAsync(Single(MediaType.Video, SpaceWithFree(free), duration: 3600))).Should().Be(passes);

    [Theory]
    [InlineData(AnHourAtTwoGigabits + 1, true)]
    [InlineData(AnHourAtTwoGigabits, false)]
    public async Task InvokeAsync_LongVideoAtAHighBitrate_IsEstimatedWithoutOverflowingAsync(long free, bool passes)
        => (await PassesAsync(Single(MediaType.Video, SpaceWithFree(free), duration: 3600), Middleware(2_000_000))).Should().Be(passes);

    [Theory]
    [InlineData(5_001, true)]
    [InlineData(5_000, false)]
    public async Task InvokeAsync_VideoOfUnknownLength_IsEstimatedAtItsOriginalsSizeAsync(long free, bool passes)
        => (await PassesAsync(Single(MediaType.Video, SpaceWithFree(free), originalBytes: 5_000))).Should().Be(passes);

    [Theory]
    [InlineData(FourSecondsOfVideo + 1, true)]
    [InlineData(FourSecondsOfVideo, false)]
    public async Task InvokeAsync_LivePhoto_AdmitsItsVideoAtTheVideosLengthAsync(long free, bool passes)
        => (await PassesAsync(Pair(SpaceWithFree(free), FileOutcome.New))).Should().Be(passes);

    [Theory]
    [InlineData(81, true)]
    [InlineData(80, false)]
    public async Task InvokeAsync_LivePhotoWhoseVideoDeclaresMoreThanItHolds_IsEstimatedAtItsSizeAsync(long free, bool passes)
        => (await PassesAsync(Pair(SpaceWithFree(free), FileOutcome.New, EmbeddedFixtures.Read("exif-image.png")[..80]))).Should().Be(passes);

    [Fact]
    public async Task InvokeAsync_LivePhotoWhoseVideoDefersToAnotherRow_AdmitsOnlyThePhotoAsync()
        => (await PassesAsync(Pair(SpaceWithFree(1), FileOutcome.DuplicateCopy))).Should().BeTrue();

    [Fact]
    public async Task InvokeAsync_LivePhoto_HoldsItsVideoForThePairedWriterAsync()
    {
        var context = Pair(SpaceWithFree(FourSecondsOfVideo + 1), FileOutcome.New);
        await PassesAsync(context);

        FluentActions.Invoking(() => context.Space.Admit(Guid.NewGuid(), ProxyPart.Primary, 1))
            .Should().Throw<WaitingForSpaceException>();
        FluentActions.Invoking(() => context.Space.Admit(context.AttemptId, ProxyPart.Video, FourSecondsOfVideo))
            .Should().NotThrow();
    }
}
