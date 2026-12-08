using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using MetadataExtractor.Formats.QuickTime;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NodaTime;
using System.Buffers.Binary;
using System.IO.Abstractions.TestingHelpers;
using System.Text;
using ErrorMetric = ImageMagick.ErrorMetric;
using ExifProfile = ImageMagick.ExifProfile;
using ExifTag = ImageMagick.ExifTag;
using HeicReadDefines = ImageMagick.Formats.HeicReadDefines;
using MagickColors = ImageMagick.MagickColors;
using MagickFormat = ImageMagick.MagickFormat;
using MagickImage = ImageMagick.MagickImage;
using MagickReadSettings = ImageMagick.MagickReadSettings;
using Rational = ImageMagick.Rational;

namespace Anichron.Worker.Tests.Unit.Ingestion.Middlewares;

public sealed class MetadataExtractionMiddlewareTests
{
    // Minimal JPEG with EXIF IFD0: Width=100, Height=200, Orientation=6 (90°)
    private static readonly byte[] JpegWithExif =
    [
        0xFF, 0xD8,                                                               // SOI
        0xFF, 0xE1, 0x00, 0x3A,                                                  // APP1 marker + length (58)
        0x45, 0x78, 0x69, 0x66, 0x00, 0x00,                                     // "Exif\0\0"
        0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00,                        // TIFF LE header; IFD0 at offset 8
        0x03, 0x00,                                                               // 3 IFD entries
        0x00, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x64, 0x00, 0x00, 0x00, // Width = 100
        0x01, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0xC8, 0x00, 0x00, 0x00, // Height = 200
        0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x06, 0x00, 0x00, 0x00, // Orientation = 6
        0x00, 0x00, 0x00, 0x00,                                                  // Next IFD = 0
        0xFF, 0xD9,                                                               // EOI
    ];

    private static readonly byte[] JpegWithoutExif = [0xFF, 0xD8, 0xFF, 0xD9];

    private static byte[] JpegWithOrientation(byte orientation)
    {
        var bytes = JpegWithExif.ToArray();
        bytes[Array.IndexOf(bytes, (byte)0x12) + 8] = orientation;
        return bytes;
    }

    private static IngestionContext MakeContext(
        string path = "/abs/photo.jpg", string? contentHash = "deadbeef", MediaType mediaType = MediaType.Image) => new()
        {
            Item = new SingleFileItem(path, "photo.jpg", mediaType),
            Config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = Guid.NewGuid(),
            ContentHash = contentHash,
        };

    private static MetadataExtractionMiddleware MakeMiddleware(MockFileSystem fs, ILogger<MetadataExtractionMiddleware>? logger = null)
        => new(fs, logger ?? Substitute.For<ILogger<MetadataExtractionMiddleware>>());

    // ==========================================================================
    // InvokeAsync
    // ==========================================================================

    [Fact]
    public async Task InvokeAsync_Always_CallsNextAsync()
    {
        var fs = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            ["/abs/photo.jpg"] = new MockFileData(JpegWithExif),
        });
        var nextCalled = false;
        Task NextAsync(IngestionContext ctx, CancellationToken ct)
        {
            _ = (ctx, ct);
            nextCalled = true;
            return Task.CompletedTask;
        }

        await MakeMiddleware(fs).InvokeAsync(MakeContext("/abs/photo.jpg"), NextAsync, CancellationToken.None);

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task InvokeAsync_Always_SetsMetadataOnContextAsync()
    {
        var fs = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            ["/abs/photo.jpg"] = new MockFileData(JpegWithExif),
        });
        var context = MakeContext("/abs/photo.jpg");

        await MakeMiddleware(fs).InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);

        context.Extracted.Should().NotBeNull();
    }

    [Fact]
    public async Task InvokeAsync_ValidJpegExif_ExtractsCorrectDimensionsAsync()
    {
        var fs = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            ["/abs/photo.jpg"] = new MockFileData(JpegWithExif),
        });
        var context = MakeContext("/abs/photo.jpg");

        await MakeMiddleware(fs).InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);

        context.Extracted!.Description.Width.Should().Be(100);
        context.Extracted.Description.Height.Should().Be(200);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    [InlineData(5, 5)]
    [InlineData(6, 6)]
    [InlineData(7, 7)]
    [InlineData(8, 8)]
    [InlineData(0, 1)]
    [InlineData(9, 1)]
    public async Task InvokeAsync_ExifOrientation_StoresRawTagOrDefaultsToUprightAsync(byte tag, int expected)
    {
        var fs = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            ["/abs/photo.jpg"] = new MockFileData(JpegWithOrientation(tag)),
        });
        var context = MakeContext("/abs/photo.jpg");

        await MakeMiddleware(fs).InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);

        context.Extracted!.Description.Orientation.Should().Be(expected);
    }

    [Fact]
    public async Task InvokeAsync_MissingExif_SetsSafeDefaultsAsync()
    {
        var fs = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            ["/abs/photo.jpg"] = new MockFileData(JpegWithoutExif),
        });
        var context = MakeContext("/abs/photo.jpg");

        await MakeMiddleware(fs).InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);

        context.Extracted.Should().Be(new ExtractedMedia(null, new MediaDescription(0, 0, 1, null, null, null, null, null, null)));
    }

    [Fact]
    public async Task InvokeAsync_UnreadableFile_SetsEmptyMetadataAsync()
    {
        var fs = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            ["/abs/photo.jpg"] = new MockFileData([0x00, 0x00, 0x00, 0x00]),
        });
        var context = MakeContext("/abs/photo.jpg");

        await MakeMiddleware(fs).InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);

        context.Extracted.Should().Be(new ExtractedMedia(null, new MediaDescription(0, 0, 1, null, null, null, null, null, null)));
    }

    // ==========================================================================
    // Real files: size, orientation and duration
    // ==========================================================================

    private static byte[] Fixture(string name) => EmbeddedFixtures.Read(name);

    // The maintainer's stripped iPhone photo: stored 4032x3024, irot 270, EXIF orientation 6.
    private const int HeicIrotAngleOffset = 2401;
    private const int HeicExifOrientationOffset = 54180;

    private static byte[] HeicPatched(int offset, byte value)
    {
        var heic = Fixture("iphone-4732.heic");
        heic[offset] = value;
        return heic;
    }

    private static async Task<ExtractedMedia> ExtractFromAsync(byte[] file, MediaType mediaType, ILogger<MetadataExtractionMiddleware>? logger = null)
    {
        var fs = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            ["/abs/media"] = new MockFileData(file),
        });
        var context = MakeContext("/abs/media", mediaType: mediaType);

        await MakeMiddleware(fs, logger).InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);

        return context.Extracted!;
    }

    private static async Task<MediaDescription> ExtractAsync(byte[] file) => (await ExtractFromAsync(file, MediaType.Image)).Description;

    [Theory]
    [InlineData("exif-camera.jpg", 48, 32)]
    [InlineData("exif-image.png", 40, 24)]
    [InlineData("exif-image.tiff", 56, 36)]
    [InlineData("exif-image.gif", 44, 28)]
    [InlineData("exif-image.webp", 52, 30)]
    [InlineData("exif-image.bmp", 36, 20)]
    [InlineData("iphone-4732.heic", 4032, 3024)]
    [InlineData("exif-image.avif", 60, 44)]
    [InlineData("avif-grid.avif", 1024, 770)]
    public async Task InvokeAsync_Image_StoresItsPixelSizeAsync(string name, int width, int height)
    {
        var exif = await ExtractAsync(Fixture(name));

        (exif.Width, exif.Height).Should().Be((width, height));
    }

    [Fact]
    public async Task InvokeAsync_HeicWithIrot270_StoresOrientation6Async()
        => (await ExtractAsync(Fixture("iphone-4732.heic"))).Orientation.Should().Be(6);

    [Fact]
    public async Task InvokeAsync_HeicWhoseExifDisagreesWithIrot_StoresTheOrientationFromIrotAsync()
        => (await ExtractAsync(HeicPatched(HeicExifOrientationOffset, 1))).Orientation.Should().Be(6);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 8)]
    [InlineData(2, 3)]
    public async Task InvokeAsync_HeicIrot_MapsToTheEquivalentExifOrientationAsync(byte quarterTurns, int expected)
        => (await ExtractAsync(HeicPatched(HeicIrotAngleOffset, quarterTurns))).Orientation.Should().Be(expected);

    // Stored 64x32, black with a red 16x16 top-left corner; named after the transforms their ipma lists, in order.
    [Theory]
    [InlineData("heif-irot90-imir0.heic", 5)]
    [InlineData("heif-imir0-irot90.heic", 7)]
    [InlineData("heif-irot180-imir1.heic", 4)]
    public async Task InvokeAsync_MirroredHeic_StoresItsRotationAndMirrorInTheirOrderAsync(string name, int orientation)
    {
        var exif = await ExtractAsync(Fixture(name));

        (exif.Width, exif.Height, exif.Orientation).Should().Be((64, 32, orientation));
    }

    [Fact]
    public async Task InvokeAsync_HeicWhoseTransformsTheReaderFailsOn_IsUprightAndKeepsTheRestAsync()
    {
        var logger = new FakeLogger<MetadataExtractionMiddleware>();
        byte[] boxTooLargeToAddress = [0, 0, 0, 1, .. "free"u8, 0x80, 0, 0, 0, 0, 0, 0, 0];

        var exif = (await ExtractFromAsync([.. Fixture("heif-irot90-imir0.heic"), .. boxTooLargeToAddress], MediaType.Image, logger)).Description;

        (exif.Width, exif.Height, exif.Orientation).Should().Be((64, 32, 1));
        logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Should().Match<FakeLogRecord>(r => r.Level == LogLevel.Debug
                && r.Message == "Failed to read the HEIF primary item of /abs/media; the photo is stored upright and uncropped."
                && r.Exception is OverflowException);
    }

    [Theory]
    [InlineData("heif-irot90-imir0.heic")]
    [InlineData("heif-imir0-irot90.heic")]
    [InlineData("heif-irot180-imir1.heic")]
    [InlineData("iphone-4732.heic")]
    [InlineData("avif-alpha-irot90.avif")]
    public async Task InvokeAsync_Heif_StoresTheOrientationItsDecoderShowsAsync(string name)
    {
        var original = Fixture(name);
        var orientation = (await ExtractAsync(original)).Orientation;
        using var decoded = await new MagickImageDecoder().DecodeAsync(original, TestContext.Current.CancellationToken);
        using var stored = StoredPixels(original);
        stored.Orientation = (ImageMagick.Orientation)orientation;

        stored.AutoOrient();

        (stored.Width, stored.Height).Should().Be(((uint)decoded.Size.Width, (uint)decoded.Size.Height));
        stored.Compare(decoded.Pixels, ErrorMetric.Absolute).Should().Be(0);
    }

    private static MagickImage StoredPixels(byte[] heif)
    {
        var stored = new MagickImage(heif, new MagickReadSettings
        {
            Format = heif.AsSpan(8, 4).SequenceEqual("avif"u8) ? MagickFormat.Avif : MagickFormat.Heic,
            Defines = new HeicReadDefines { PreserveOrientation = true },
        })
        {
            BackgroundColor = MagickColors.White,
        };
        stored.Alpha(ImageMagick.AlphaAction.Remove);
        return stored;
    }

    // The clap fixtures are libavif's 12x34 clap_irot_imir_non_essential.avif with fields rewritten in place: an
    // unknown fourcc hides irot or imir, an ipma entry is reordered, or the clap's offsets changed.
    [Theory]
    [InlineData("exif-image.heif")]
    [InlineData("exif-image.avif")]
    [InlineData("avif-grid.avif")]
    [InlineData("avif-alpha-irot90.avif")]
    [InlineData("avif-clap.avif")]
    [InlineData("avif-clap-irot90.avif")]
    [InlineData("avif-irot90-clap.avif")]
    [InlineData("avif-clap-irot90-imir1.avif")]
    [InlineData("avif-clap-odd-offset.avif")]
    [InlineData("avif-clap-clamped.avif")]
    [InlineData("heif-irot90-imir0.heic")]
    [InlineData("iphone-4732.heic")]
    public async Task InvokeAsync_Heif_StoresTheSizeItsDecoderOutputsAsync(string name)
    {
        var original = Fixture(name);
        var stored = await ExtractAsync(original);
        using var decoded = await new MagickImageDecoder().DecodeAsync(original, TestContext.Current.CancellationToken);

        var upright = ExifOrientation.SwapsAxes(stored.Orientation) ? (stored.Height, stored.Width) : (stored.Width, stored.Height);

        upright.Should().Be((decoded.Size.Width, decoded.Size.Height));
    }

    [Theory]
    [InlineData("exif-image.heif", 46, 26, 1)]
    [InlineData("avif-clap.avif", 8, 10, 1)]
    [InlineData("avif-clap-irot90.avif", 8, 10, 8)]
    [InlineData("avif-irot90-clap.avif", 6, 8, 8)]
    [InlineData("avif-clap-irot90-imir1.avif", 8, 10, 7)]
    [InlineData("avif-clap-odd-offset.avif", 8, 10, 1)]
    [InlineData("avif-clap-clamped.avif", 6, 8, 1)]
    [InlineData("avif-alpha-irot90.avif", 512, 256, 8)]
    public async Task InvokeAsync_CroppedOrTurnedHeif_StoresItsCroppedSizeAndOrientationAsync(string name, int width, int height, int orientation)
    {
        var exif = await ExtractAsync(Fixture(name));

        (exif.Width, exif.Height, exif.Orientation).Should().Be((width, height, orientation));
    }

    [Fact]
    public async Task InvokeAsync_AvifWithExif_IsDatedByItsClockTimeAndOffsetAsync()
    {
        var extracted = await ExtractFromAsync(Fixture("exif-image.avif"), MediaType.Image);

        extracted.Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2025, 6, 14, 9, 30, 0), Offset.FromHours(2)));
        (extracted.Description.CameraMake, extracted.Description.CameraModel).Should().Be(("Anichron", "Fixture Camera"));
    }

    [Fact]
    public async Task InvokeAsync_AnimatedAvif_StoresNoSizeAsync()
    {
        var exif = await ExtractAsync(Fixture("animated.avif"));

        (exif.Width, exif.Height).Should().Be((0, 0));
    }

    // Both MOVs carry an audio track (0x0) before the 1920x1080 video track; the portrait one is
    // rotated -90 as an iPhone records it.
    [Theory]
    [InlineData("exif-portrait.mov", 6)]
    [InlineData("exif-landscape.mov", 1)]
    public async Task InvokeAsync_Mov_StoresTheVideoTrackSizeWithItsRotationAsOrientationAsync(string name, int orientation)
    {
        var exif = await ExtractAsync(Fixture(name));

        (exif.Width, exif.Height, exif.Orientation).Should().Be((1920, 1080, orientation));
    }

    [Theory]
    [InlineData("exif-portrait.mov", 4)]
    [InlineData("exif-clip.mp4", 4)]
    [InlineData("exif-clip.m4v", 3)]
    [InlineData("exif-clip.avi", 3)]
    public async Task InvokeAsync_Video_StoresItsDurationInWholeSecondsAsync(string name, int seconds)
        => (await ExtractAsync(Fixture(name))).DurationInSeconds.Should().Be(seconds);

    [Theory]
    [InlineData("exif-clip.mp4", 64, 48)]
    [InlineData("exif-clip.m4v", 72, 40)]
    [InlineData("exif-clip.avi", 80, 60)]
    public async Task InvokeAsync_Video_StoresItsUprightPixelSizeAsync(string name, int width, int height)
    {
        var exif = await ExtractAsync(Fixture(name));

        (exif.Width, exif.Height, exif.Orientation).Should().Be((width, height, 1));
    }

    // ==========================================================================
    // Real files: the recorded date and position
    // ==========================================================================

    private static byte[] JpegTakenInAuckland()
    {
        static Rational[] Dms(uint degrees, uint minutes, uint seconds) => [new(degrees, 1), new(minutes, 1), new(seconds, 1)];
        var profile = new ExifProfile();
        profile.SetValue(ExifTag.DateTimeOriginal, "2026:10:30 19:09:51");
        profile.SetValue(ExifTag.OffsetTimeOriginal, "+13:00");
        profile.SetValue(ExifTag.GPSLatitudeRef, "S");
        profile.SetValue(ExifTag.GPSLatitude, Dms(36, 51, 0));
        profile.SetValue(ExifTag.GPSLongitudeRef, "E");
        profile.SetValue(ExifTag.GPSLongitude, Dms(174, 45, 36));
        using var image = new MagickImage(MagickColors.Black, 8, 6);
        image.SetProfile(profile);
        return image.ToByteArray(MagickFormat.Jpeg);
    }

    [Fact]
    public async Task InvokeAsync_PhotoWithOffsetAndPosition_RecordsBothAsync()
    {
        var extracted = await ExtractFromAsync(JpegTakenInAuckland(), MediaType.Image);

        extracted.Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2026, 10, 30, 19, 9, 51), Offset.FromHours(13)));
        extracted.Description.Latitude.Should().BeApproximately(-36.85, 1e-9);
        extracted.Description.Longitude.Should().BeApproximately(174.76, 1e-9);
    }

    [Fact]
    public async Task InvokeAsync_VideoItem_IsUndatedWhateverItsExifSaysAsync()
        => (await ExtractFromAsync(JpegTakenInAuckland(), MediaType.Video)).Recorded.Should().BeNull();

    // ==========================================================================
    // Apple's creation date
    // ==========================================================================

    // Its movie header says 06:10:41Z.
    private const string AppleCreationDateMov = "apple-creationdate.mov";

    [Fact]
    public async Task InvokeAsync_VideoWithAnAppleCreationDate_IsDatedByItsClockTimeAndKeepsTheRestAsync()
    {
        var extracted = await ExtractFromAsync(Fixture(AppleCreationDateMov), MediaType.Video);

        extracted.Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2026, 10, 30, 19, 10, 45), Offset.FromHours(13)));
        (extracted.Description.Width, extracted.Description.Height, extracted.Description.DurationInSeconds).Should().Be((64, 48, 3));
    }

    [Fact]
    public async Task InvokeAsync_PhotoItemWithAnAppleCreationDate_IsNotDatedByItAsync()
        => (await ExtractFromAsync(Fixture(AppleCreationDateMov), MediaType.Image)).Recorded.Should().BeNull();

    [Fact]
    public void MetadataExtractor_StillHandsOverAppleCreationDateWithoutItsOffset()
    {
        using var stream = new MemoryStream(Fixture(AppleCreationDateMov));

        MetadataExtractor.ImageMetadataReader.ReadMetadata(stream).OfType<QuickTimeMetadataHeaderDirectory>().Should().ContainSingle()
            .Which.GetObject(QuickTimeMetadataHeaderDirectory.TagCreationDate).Should().BeOfType<DateTime>(
                "MetadataExtractor now reads Apple's creation date with its offset (upstream #475): delete AppleCreationDates, "
                + "the raw-value argument of MetadataExtractionMiddleware.Extract and this test, read the library's DateTimeOffset "
                + "in RecordedDates.AppleCreationDate, and update docs/architecture/ingestion.md");
    }

    private static byte[] Atom(uint type, params byte[][] body)
    {
        var content = body.SelectMany(part => part).ToArray();
        var atom = new byte[8 + content.Length];
        BinaryPrimitives.WriteUInt32BigEndian(atom, (uint)atom.Length);
        BinaryPrimitives.WriteUInt32BigEndian(atom.AsSpan(4), type);
        content.CopyTo(atom, 8);
        return atom;
    }

    private static byte[] Atom(string type, params byte[][] body) => Atom(BinaryPrimitives.ReadUInt32BigEndian(Encoding.ASCII.GetBytes(type)), body);

    private static byte[] UInt32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value);

    // Created 2026-10-30 06:10:41Z, a duration of 4 s.
    private static byte[] MovieHeader()
        => Atom("mvhd", new byte[4], UInt32(3_876_185_441), UInt32(3_876_185_441), UInt32(1000), UInt32(4000), new byte[80]);

    private static byte[] Keys(params string[] keys)
        => Atom("keys", [new byte[4], UInt32((uint)keys.Length), .. keys.Select(key => Atom("mdta", Utf8(key)))]);

    private static byte[] Item(uint keyIndex, string value) => Atom(keyIndex, Atom("data", UInt32(1), new byte[4], Utf8(value)));

    private static byte[] QuickTime(params byte[][] moovAfterTheHeader)
        => [.. Atom("ftyp", Utf8("qt  "), new byte[4], Utf8("qt  ")), .. Atom("moov", [MovieHeader(), .. moovAfterTheHeader])];

    private const string CreationDateKey = "com.apple.quicktime.creationdate";

    private static Task<ExtractedMedia> ExtractVideoAsync(byte[] file) => ExtractFromAsync(file, MediaType.Video);

    [Fact]
    public async Task InvokeAsync_HandBuiltAppleCreationDate_DatesTheVideoAsync()
        => (await ExtractVideoAsync(QuickTime(Atom("meta", Keys(CreationDateKey), Atom("ilst", Item(1, "2026-10-30T19:10:45+13:00"))))))
            .Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2026, 10, 30, 19, 10, 45), Offset.FromHours(13)));

    [Fact]
    public async Task InvokeAsync_AppleCreationDateAfterOtherKeys_DatesTheVideoAsync()
        => (await ExtractVideoAsync(QuickTime(Atom("meta",
                Keys("com.apple.quicktime.make", CreationDateKey),
                Atom("ilst", Item(1, "Apple"), Item(2, "2026-10-30T19:10:45+13:00"))))))
            .Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2026, 10, 30, 19, 10, 45), Offset.FromHours(13)));

    // Type 0 (implicit) keeps MetadataExtractor from reading the name atom into the value.
    [Fact]
    public async Task InvokeAsync_AppleCreationDateItemWithANameAtom_IsDatedByItsDataAsync()
        => (await ExtractVideoAsync(QuickTime(Atom("meta", Keys(CreationDateKey), Atom("ilst",
                Atom(1, Atom("data", UInt32(0), new byte[4], Utf8("2026-10-30T19:10:45+13:00")), Atom("name", new byte[8], Utf8("creationdate"))))))))
            .Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2026, 10, 30, 19, 10, 45), Offset.FromHours(13)));

    public static TheoryData<string, byte[]> VideosWithoutAnAppleCreationDate => new()
    {
        { "no meta", QuickTime() },
        { "no creation-date key", QuickTime(Atom("meta", Keys("com.apple.quicktime.make"), Atom("ilst", Item(1, "2026-10-30T19:10:45+13:00")))) },
        { "the key without an item", QuickTime(Atom("meta", Keys(CreationDateKey), Atom("ilst"))) },
        { "the key in another meta child", QuickTime(Atom("meta", Keys(CreationDateKey), Atom("free", Item(1, "2026-10-30T19:10:45+13:00")))) },
        { "the key outside meta", QuickTime(Atom("udta", Keys(CreationDateKey), Atom("ilst", Item(1, "2026-10-30T19:10:45+13:00")))) },
        { "a truncated item list", QuickTime(Atom("meta", Keys(CreationDateKey), Atom("ilst", Item(1, "2026-10-30T19:10:45+13:00"))))[..^20] },
    };

    [Fact]
    public async Task InvokeAsync_VideoTheHeifReaderWouldFailOn_IsNotReadAsAHeifAsync()
    {
        var logger = new FakeLogger<MetadataExtractionMiddleware>();
        byte[] boxTooLargeToAddress = [0, 0, 0, 1, .. "free"u8, 0x80, 0, 0, 0, 0, 0, 0, 0];

        var extracted = await ExtractFromAsync([.. QuickTime(), .. Atom("meta", new byte[4], boxTooLargeToAddress)], MediaType.Video, logger);

        extracted.Description.DurationInSeconds.Should().Be(4);
        logger.Collector.GetSnapshot().Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(VideosWithoutAnAppleCreationDate))]
    public async Task InvokeAsync_VideoWithoutAReadableAppleCreationDate_IsDatedByItsMovieHeaderAndKeepsItsDurationAsync(string _, byte[] file)
    {
        var extracted = await ExtractVideoAsync(file);

        extracted.Recorded.Should().Be(new RecordedDate.Moment(Instant.FromUtc(2026, 10, 30, 6, 10, 41)));
        extracted.Description.DurationInSeconds.Should().Be(4);
    }

    // ==========================================================================
    // Broken files
    // ==========================================================================

    [Theory]
    [InlineData("")]
    [InlineData("not an image")]
    public async Task InvokeAsync_FileNoReaderRecognises_IsLoggedAtDebugWithoutTheExceptionAsync(string content)
    {
        var logger = new FakeLogger<MetadataExtractionMiddleware>();

        var extracted = await ExtractFromAsync(Encoding.ASCII.GetBytes(content), MediaType.Image, logger);

        extracted.Should().Be(ExtractedMedia.Empty);
        logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Should().Match<FakeLogRecord>(r => r.Level == LogLevel.Debug
                && r.Message.StartsWith("Failed to extract metadata from /abs/media: ", StringComparison.Ordinal)
                && r.Exception == null);
    }

    [Theory]
    [InlineData("iphone-4732.heic", 20, MediaType.Image)]
    [InlineData("iphone-4732.heic", 4000, MediaType.Image)]
    [InlineData("iphone-4732.heic", 1_258_027, MediaType.Image)]
    [InlineData("exif-clip.mp4", 1600, MediaType.Video)]
    [InlineData("apple-creationdate.mov", 100, MediaType.Video)]
    [InlineData("apple-creationdate.mov", 8000, MediaType.Video)]
    public async Task InvokeAsync_FileCutShort_LogsNoWarningAsync(string name, int length, MediaType mediaType)
    {
        var logger = new FakeLogger<MetadataExtractionMiddleware>();

        await ExtractFromAsync(Fixture(name)[..length], mediaType, logger);

        logger.Collector.GetSnapshot().Should().AllSatisfy(r => r.Level.Should().Be(LogLevel.Debug));
    }

    [Fact]
    public async Task InvokeAsync_FileThatCannotBeOpened_IsLoggedAsAWarningWithTheExceptionAsync()
    {
        var logger = new FakeLogger<MetadataExtractionMiddleware>();

        var context = MakeContext();

        await MakeMiddleware(new MockFileSystem(), logger).InvokeAsync(context, (_, _) => Task.CompletedTask, CancellationToken.None);

        context.Extracted.Should().Be(ExtractedMedia.Empty);
        logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Should().Match<FakeLogRecord>(r => r.Level == LogLevel.Warning
                && r.Message == "Failed to extract metadata from /abs/photo.jpg."
                && r.Exception is FileNotFoundException);
    }

    private static byte[] QuickTimeTheReaderFailsOn()
        => QuickTime(Atom("meta", Keys(CreationDateKey, "com.apple.quicktime.make"), Atom("ilst", Atom(1, Atom("data")), Item(2, "Apple"))));

    [Fact]
    public async Task InvokeAsync_AppleCreationDateTheReaderFailsOn_IsNoDateAndKeepsTheRestAsync()
    {
        var logger = new FakeLogger<MetadataExtractionMiddleware>();

        var extracted = await ExtractFromAsync(QuickTimeTheReaderFailsOn(), MediaType.Video, logger);

        extracted.Recorded.Should().Be(new RecordedDate.Moment(Instant.FromUtc(2026, 10, 30, 6, 10, 41)));
        extracted.Description.DurationInSeconds.Should().Be(4);
        logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Should().Match<FakeLogRecord>(r => r.Level == LogLevel.Debug && r.Message.Contains("/abs/media") && r.Exception != null);
    }

    [Fact]
    public async Task InvokeAsync_PhotoItem_IsNotReadForAnAppleCreationDateAsync()
    {
        var logger = new FakeLogger<MetadataExtractionMiddleware>();

        await ExtractFromAsync(QuickTimeTheReaderFailsOn(), MediaType.Image, logger);

        logger.Collector.GetSnapshot().Should().BeEmpty();
    }
}
