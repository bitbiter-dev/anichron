using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using Microsoft.Extensions.Logging;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion;

public sealed class MediaFormatsTests
{
    // ==========================================================================
    // Of
    // ==========================================================================

    [Theory]
    [InlineData("/photo.jpg", "JPEG", MediaType.Image)]
    [InlineData("/photo.jpeg", "JPEG", MediaType.Image)]
    [InlineData("/photo.png", "PNG", MediaType.Image)]
    [InlineData("/photo.heic", "HEIC", MediaType.Image)]
    [InlineData("/photo.heif", "HEIF", MediaType.Image)]
    [InlineData("/photo.avif", "AVIF", MediaType.Image)]
    [InlineData("/photo.gif", "GIF", MediaType.Image)]
    [InlineData("/photo.webp", "WebP", MediaType.Image)]
    [InlineData("/photo.tiff", "TIFF", MediaType.Image)]
    [InlineData("/photo.tif", "TIFF", MediaType.Image)]
    [InlineData("/photo.bmp", "BMP", MediaType.Image)]
    [InlineData("/video.mov", "QuickTime", MediaType.Video)]
    [InlineData("/video.mp4", "MP4", MediaType.Video)]
    [InlineData("/video.m4v", "MP4", MediaType.Video)]
    [InlineData("/video.avi", "AVI", MediaType.Video)]
    public void Of_AcceptedExtension_IsItsFormatAndType(string path, string name, MediaType type)
    {
        var format = MediaFormats.Of(path);

        format.Should().NotBeNull();
        (format.Name, format.Type).Should().Be((name, type));
    }

    [Theory]
    [InlineData("/photo.JPG", "JPEG")]
    [InlineData("/photo.Jpeg", "JPEG")]
    [InlineData("/photo.HEIC", "HEIC")]
    [InlineData("/photo.AVIF", "AVIF")]
    [InlineData("/video.MOV", "QuickTime")]
    [InlineData("/video.Mp4", "MP4")]
    public void Of_ExtensionInAnotherCase_IsTheSameFormat(string path, string name)
    {
        var format = MediaFormats.Of(path);

        format.Should().NotBeNull();
        format.Name.Should().Be(name);
    }

    [Theory]
    [InlineData("/document.pdf")]
    [InlineData("/archive.zip")]
    [InlineData("/text.txt")]
    [InlineData("/noextension")]
    [InlineData("/video.mkv")]
    [InlineData("/video.wmv")]
    [InlineData("/photo.jpg.part")]
    public void Of_ExtensionNotAccepted_IsNull(string path)
        => MediaFormats.Of(path).Should().BeNull();

    [Theory]
    [InlineData("/photo.heic", "Photo")]
    [InlineData("/photo.heif", "Photo")]
    [InlineData("/video.mov", "Video")]
    [InlineData("/photo.avif", "None")]
    [InlineData("/photo.jpg", "None")]
    [InlineData("/video.mp4", "None")]
    public void Of_Extension_GivesItsLivePhotoRole(string path, string role)
        => MediaFormats.Of(path)!.LivePhoto.Should().Be(Enum.Parse<LivePhotoRole>(role));

    [Fact]
    public void All_EveryVideoFormatNamesItsDemuxer()
        => MediaFormats.All.Where(format => format.Type == MediaType.Video)
            .Should().NotBeEmpty().And.OnlyContain(format => !string.IsNullOrEmpty(format.Demuxer));

    [Fact]
    public void All_NoExtensionBelongsToTwoFormats()
        => MediaFormats.All.SelectMany(format => format.Extensions).Should().OnlyHaveUniqueItems();

    // ==========================================================================
    // Guard: every format has a real file the Worker reads
    // ==========================================================================

    private static Dictionary<string, string> PhotoFixtures => new()
    {
        ["JPEG"] = "exif-camera.jpg",
        ["PNG"] = "exif-image.png",
        ["HEIC"] = "iphone-4732.heic",
        ["HEIF"] = "exif-image.heif",
        ["AVIF"] = "exif-image.avif",
        ["GIF"] = "exif-image.gif",
        ["WebP"] = "exif-image.webp",
        ["TIFF"] = "exif-image.tiff",
        ["BMP"] = "exif-image.bmp",
    };

    private static Dictionary<string, string> VideoFixtures => new()
    {
        ["QuickTime"] = "exif-landscape.mov",
        ["MP4"] = "exif-clip.mp4",
        ["AVI"] = "exif-clip.avi",
    };

    private static Dictionary<string, string> FixtureOfEachFormat
        => PhotoFixtures.Concat(VideoFixtures).ToDictionary();

    public static TheoryData<string> FormatNames => [.. FixtureOfEachFormat.Keys];

    public static TheoryData<string> PhotoFormatNames => [.. PhotoFixtures.Keys];

    [Fact]
    public void Guard_EveryFormatHasAFixtureOfItsTypeAndEveryFixtureAFormat()
    {
        PhotoFixtures.Keys.Should().BeEquivalentTo(Names(MediaType.Image));
        VideoFixtures.Keys.Should().BeEquivalentTo(Names(MediaType.Video));
    }

    private static IEnumerable<string> Names(MediaType type)
        => MediaFormats.All.Where(format => format.Type == type).Select(format => format.Name);

    [Theory]
    [MemberData(nameof(FormatNames))]
    public async Task Guard_FormatsFixture_IsReadAtANonZeroSizeAsync(string name)
    {
        var format = MediaFormats.All.Single(f => f.Name == name);
        var path = "/abs/media" + format.Extensions[0];
        var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            [path] = new MockFileData(EmbeddedFixtures.Read(FixtureOfEachFormat[name])),
        });
        var context = new IngestionContext
        {
            Item = new SingleFileItem(path, "media" + format.Extensions[0], format.Type),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.Held(fileSystem, path),
        };
        var middleware = new MetadataExtractionMiddleware(Substitute.For<ILogger<MetadataExtractionMiddleware>>());

        await middleware.InvokeAsync(context, (_, _) => Task.CompletedTask, TestContext.Current.CancellationToken);

        context.Extracted!.Description.Width.Should().BePositive();
        context.Extracted.Description.Height.Should().BePositive();
    }

    [Theory]
    [MemberData(nameof(PhotoFormatNames))]
    public async Task Guard_PhotoFormatsFixture_DecodesAsync(string name)
    {
        using var image = await new MagickImageDecoder().DecodeAsync(
            EmbeddedFixtures.Read(FixtureOfEachFormat[name]), [], TestContext.Current.CancellationToken);

        image.Size.Width.Should().BePositive();
    }
}
