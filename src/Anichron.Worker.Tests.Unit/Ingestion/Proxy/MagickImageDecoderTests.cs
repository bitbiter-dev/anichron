using Anichron.Testing.Time;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Tests.Unit.TestDoubles;
using ImageMagick;
using System.Buffers.Binary;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;
using static Anichron.Worker.Tests.Unit.Ingestion.JpegParts;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class MagickImageDecoderTests
{
    private static Task<UprightImage> DecodeAsync(byte[] original, params IReadOnlyCollection<ProxyBound> bounds)
        => PictureMemories.Decoder().DecodeAsync(original, bounds, TestContext.Current.CancellationToken);

    private static ProxyBound Preview => new(ProxyEdge.LongEdge, 200);
    private static ProxyBound Thumbnail => new(ProxyEdge.ShortEdge, 30);

    private static ProxyBound[] Named(string names) => [.. names.Split(' ').Select(name => name switch
    {
        "preview" => Preview,
        "thumbnail" => Thumbnail,
        "every-pixel" => new ProxyBound(ProxyEdge.LongEdge, 960),
        _ => throw new InvalidOperationException($"Not a bound name: {name}."),
    })];

    [Theory]
    [InlineData("iphone-4732.heic", 3024, 4032)]
    [InlineData("burst-4386.jpg", 400, 300)]
    [InlineData("exif-image.png", 40, 24)]
    [InlineData("exif-image.tiff", 56, 36)]
    [InlineData("exif-image.bmp", 36, 20)]
    [InlineData("exif-image.gif", 44, 28)]
    [InlineData("exif-image.webp", 52, 30)]
    [InlineData("exif-image.heif", 46, 26)]
    [InlineData("exif-image.avif", 60, 44)]
    [InlineData("avif-grid.avif", 1024, 770)]
    [InlineData("avif-alpha-irot90.avif", 256, 512)]
    [InlineData("avif-clap-irot90-imir1.avif", 10, 8)]
    public async Task DecodeAsync_CompleteSample_DecodesAtItsSizeAsync(string fixture, int width, int height)
    {
        using var image = await DecodeAsync(EmbeddedFixtures.Read(fixture));

        image.Size.Should().Be(new PixelSize(width, height));
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>")]
    [InlineData("<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [InlineData("%!PS-Adobe-3.0\n%%BoundingBox: 0 0 10 10\nshowpage\n")]
    [InlineData("push graphic-context\nviewbox 0 0 10 10\npop graphic-context\n")]
    [InlineData("msl:/etc/passwd")]
    [InlineData("")]
    public async Task DecodeAsync_BytesOfAFormatNeverAccepted_ThrowsUnreadableBeforeAnyCoderAsync(string content)
    {
        var act = () => DecodeAsync(Encoding.ASCII.GetBytes(content));

        (await act.Should().ThrowAsync<UnreadableImageException>()
            .WithMessage("The file is not in an image format the Worker reads."))
            .Which.InnerException.Should().BeNull();
    }

    [Fact]
    public async Task DecodeAsync_AnimatedAvif_ThrowsUnreadableAsync()
    {
        var act = () => DecodeAsync(EmbeddedFixtures.Read("animated.avif"));

        (await act.Should().ThrowAsync<UnreadableImageException>()
            .WithMessage("The file is not in an image format the Worker reads."))
            .Which.InnerException.Should().BeNull();
    }

    [Fact]
    public async Task DecodeAsync_AvifStillWithTheAnimationBrand_ThrowsUnreadableAsync()
    {
        var avif = EmbeddedFixtures.Read("exif-image.avif");
        "avis"u8.CopyTo(avif.AsSpan(8));

        var act = () => DecodeAsync(avif);

        await act.Should().ThrowAsync<UnreadableImageException>();
    }

    [Fact]
    public async Task DecodeAsync_AvifBrandOutsideAnFtypBox_ThrowsUnreadableAsync()
    {
        var avif = EmbeddedFixtures.Read("exif-image.avif");
        "free"u8.CopyTo(avif.AsSpan(4));

        var act = () => DecodeAsync(avif);

        await act.Should().ThrowAsync<UnreadableImageException>();
    }

    [Fact]
    public async Task DecodeAsync_AvifWithAlpha_IsFlattenedOntoWhiteAsync()
    {
        using var image = await DecodeAsync(EmbeddedFixtures.Read("avif-alpha-irot90.avif"));

        image.Pixels.HasAlpha.Should().BeFalse();
        var corner = TestImages.ColourAt(image.Pixels, 0, 0);
        (corner.R, corner.G, corner.B).Should().Be((255, 255, 255));
    }

    [Fact]
    public async Task DecodeAsync_HeicBrandOutsideAnFtypBox_ThrowsUnreadableAsync()
    {
        var heic = EmbeddedFixtures.Read("iphone-4732.heic");
        "free"u8.CopyTo(heic.AsSpan(4));

        var act = () => DecodeAsync(heic);

        await act.Should().ThrowAsync<UnreadableImageException>();
    }

    [Theory]
    [InlineData("heic")]
    [InlineData("heix")]
    [InlineData("mif1")]
    public async Task DecodeAsync_HeifStillBrand_DecodesAsHeifAsync(string brand)
    {
        var heif = EmbeddedFixtures.Read("iphone-4732.heic");
        Encoding.ASCII.GetBytes(brand).CopyTo(heif.AsSpan(8));

        using var image = await DecodeAsync(heif);

        image.Size.Should().Be(new PixelSize(3024, 4032));
    }

    [Theory]
    [InlineData("lsb", "49492A00")]
    [InlineData("msb", "4D4D002A")]
    public async Task DecodeAsync_TiffOfEitherByteOrder_DecodesAsync(string endian, string header)
    {
        using var tiff = new MagickImage(MagickColors.Red, 3, 2);
        tiff.Settings.SetDefine(MagickFormat.Tiff, "endian", endian);
        var bytes = tiff.ToByteArray(MagickFormat.Tiff);
        Convert.ToHexString(bytes[..4]).Should().Be(header);

        using var image = await DecodeAsync(bytes);

        image.Size.Should().Be(new PixelSize(3, 2));
    }

    [Theory]
    [InlineData("GIF87a")]
    [InlineData("GIF89a")]
    public async Task DecodeAsync_GifOfEitherVersion_DecodesAsync(string version)
    {
        var gif = EmbeddedFixtures.Read("exif-image.gif");
        Encoding.ASCII.GetBytes(version).CopyTo(gif.AsSpan());

        using var image = await DecodeAsync(gif);

        image.Size.Should().Be(new PixelSize(44, 28));
    }

    [Fact]
    public async Task DecodeAsync_GifWithAByteAfterItsTrailer_DecodesAsync()
    {
        using var image = await DecodeAsync([.. EmbeddedFixtures.Read("exif-image.gif"), 0x00]);

        image.Size.Should().Be(new PixelSize(44, 28));
    }

    [Fact]
    public async Task DecodeAsync_TiffWhoseSizeAndSamplesAreStoredAsBytes_DecodesAsync()
    {
        var tiff = Patched(RgbTiff(8), b =>
        {
            foreach (var tag in (ushort[])[256, 257, 277])
                b[TiffEntry(b, tag) + 2] = 1;
        });

        using var image = await DecodeAsync(tiff);

        image.Size.Should().Be(new PixelSize(8, 8));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0xA0, 0x70, 0x50);
    }

    [Theory]
    [InlineData("iphone-4732.heic", typeof(IncompleteImageException))]
    [InlineData("burst-4386.jpg", typeof(IncompleteImageException))]
    [InlineData("exif-image.webp", typeof(IncompleteImageException))]
    [InlineData("exif-image.png", typeof(IncompleteImageException))]
    [InlineData("exif-image.gif", typeof(IncompleteImageException))]
    [InlineData("exif-image.bmp", typeof(IncompleteImageException))]
    [InlineData("exif-image.avif", typeof(IncompleteImageException))]
    [InlineData("exif-image.tiff", typeof(UnreadableImageException))]
    public async Task DecodeAsync_SampleCutToHalf_ThrowsThatTheFileIsBrokenAsync(string fixture, Type expected)
    {
        var original = EmbeddedFixtures.Read(fixture);

        var act = () => DecodeAsync(original[..(original.Length / 2)]);

        (await act.Should().ThrowAsync<Exception>()).Which.Should().BeOfType(expected);
    }

    private static byte[] GreyTiff(string layout, bool bigEndian) => layout switch
    {
        "tiles" => TiffFiles.Tiled(bigEndian),
        "two-strips" => TiffFiles.InStrips(bigEndian, 256, 256),
        "one-strip" => TiffFiles.InStrips(bigEndian, TiffFiles.PictureBytes),
        _ => throw new InvalidOperationException($"Not a layout: {layout}."),
    };

    private static async Task ShouldDecodeWholeAsync(byte[] greyTiff)
    {
        using var image = await DecodeAsync(greyTiff);

        image.Size.Should().Be(new PixelSize(32, 16));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 2, 2), 200, 200, 200);
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 30, 14), 200, 200, 200);
    }

    [Theory]
    [InlineData("tiles", false)]
    [InlineData("tiles", true)]
    [InlineData("two-strips", false)]
    [InlineData("two-strips", true)]
    [InlineData("one-strip", false)]
    [InlineData("one-strip", true)]
    public Task DecodeAsync_WholeTiffWithItsDirectoryFirst_DecodesAsync(string layout, bool bigEndian)
        => ShouldDecodeWholeAsync(GreyTiff(layout, bigEndian));

    [Theory]
    [InlineData("tiles", false, typeof(IncompleteImageException))]
    [InlineData("tiles", true, typeof(IncompleteImageException))]
    [InlineData("two-strips", false, typeof(UnreadableImageException))]
    [InlineData("two-strips", true, typeof(UnreadableImageException))]
    [InlineData("one-strip", false, typeof(UnreadableImageException))]
    [InlineData("one-strip", true, typeof(UnreadableImageException))]
    public async Task DecodeAsync_TiffCutInsideItsPictureData_ThrowsThatTheFileIsBrokenAsync(string layout, bool bigEndian, Type expected)
    {
        var tiff = GreyTiff(layout, bigEndian);

        foreach (var missing in (int[])[1, 51, 256, 461, TiffFiles.PictureBytes])
        {
            var act = () => DecodeAsync(tiff[..^missing]);

            (await act.Should().ThrowAsync<Exception>($"{missing} bytes are missing")).Which.Should().BeOfType(expected);
        }
    }

    [Fact]
    public async Task DecodeAsync_TiledTiffCutInsideItsDirectory_ThrowsUnreadableAsync()
    {
        var tiff = TiffFiles.Tiled();

        for (var length = 8; length < tiff.Length - TiffFiles.PictureBytes; length++)
        {
            var act = () => DecodeAsync(tiff[..length]);

            (await act.Should().ThrowAsync<Exception>($"only {length} bytes are left"))
                .Which.Should().Match(e => e is UnreadableImageException || e is IncompleteImageException);
        }
    }

    [Fact]
    public Task DecodeAsync_WholeStripWhoseByteCountIsTooLarge_DecodesAsync()
        => ShouldDecodeWholeAsync(TiffFiles.InStrips(false, TiffFiles.PictureBytes + 1));

    [Fact]
    public Task DecodeAsync_WholeTilesWithASurplusTileListed_DecodesAsync()
        => ShouldDecodeWholeAsync(TiffFiles.TiledWithASurplusTile());

    [Theory]
    [InlineData(CompressionMethod.NoCompression)]
    [InlineData(CompressionMethod.RLE)]
    [InlineData(CompressionMethod.LZW)]
    [InlineData(CompressionMethod.Zip)]
    [InlineData(CompressionMethod.Zstd)]
    [InlineData(CompressionMethod.LZMA)]
    [InlineData(CompressionMethod.JPEG)]
    public async Task DecodeAsync_WholeCompressedTiledTiff_DecodesAsync(CompressionMethod compression)
    {
        using var source = new MagickImage(new MagickColor("#A07050"), 200, 150);
        source.Settings.Compression = compression;
        source.Settings.SetDefine(MagickFormat.Tiff, "endian", "lsb");
        source.Settings.SetDefine(MagickFormat.Tiff, "tile-geometry", "64x64");
        var tiff = source.ToByteArray(MagickFormat.Tiff);
        BinaryPrimitives.ReadUInt32LittleEndian(tiff.AsSpan(TiffEntry(tiff, TiffFiles.TileOffsets) + 4)).Should().Be(12);

        using var image = await DecodeAsync(tiff);

        image.Size.Should().Be(new PixelSize(200, 150));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 198, 148), 0xA0, 0x70, 0x50);
    }

    [Theory]
    [InlineData(CompressionMethod.NoCompression, "#A07050", 10)]
    [InlineData(CompressionMethod.RLE, "#A07050", 10)]
    [InlineData(CompressionMethod.LZW, "#A07050", 10)]
    [InlineData(CompressionMethod.Zip, "#A07050", 10)]
    [InlineData(CompressionMethod.Zstd, "#A07050", 10)]
    [InlineData(CompressionMethod.LZMA, "#A07050", 10)]
    [InlineData(CompressionMethod.JPEG, "#A07050", 10)]
    [InlineData(CompressionMethod.Fax, "#FFFFFF", 10)]
    [InlineData(CompressionMethod.Group4, "#FFFFFF", 1)]
    public async Task DecodeAsync_WholeCompressedTiffInStrips_DecodesAsync(CompressionMethod compression, string colour, int strips)
    {
        var expected = new MagickColor(colour);
        using var source = new MagickImage(expected, 200, 150);
        source.Settings.Compression = compression;
        source.Settings.SetDefine(MagickFormat.Tiff, "endian", "lsb");
        source.Settings.SetDefine(MagickFormat.Tiff, "rows-per-strip", "16");
        var tiff = source.ToByteArray(MagickFormat.Tiff);
        BinaryPrimitives.ReadUInt32LittleEndian(tiff.AsSpan(TiffEntry(tiff, TiffFiles.StripOffsets) + 4)).Should().Be((uint)strips);
        BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(TiffEntry(tiff, TiffFiles.Compression) + 8)).Should().Be(TiffCompression(compression));

        using var image = await DecodeAsync(tiff);

        image.Size.Should().Be(new PixelSize(200, 150));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 198, 148), expected.R, expected.G, expected.B);
    }

    private static ushort TiffCompression(CompressionMethod compression) => compression switch
    {
        CompressionMethod.NoCompression => 1,
        CompressionMethod.Fax => 3,
        CompressionMethod.Group4 => 4,
        CompressionMethod.LZW => 5,
        CompressionMethod.JPEG => 7,
        CompressionMethod.Zip => 8,
        CompressionMethod.RLE => 32773,
        CompressionMethod.LZMA => 34925,
        CompressionMethod.Zstd => 50000,
        _ => throw new InvalidOperationException($"Not a compression of a TIFF: {compression}."),
    };

    // An 8 pixels wide light grey picture, one row per strip. Every strip is the same bytes: PackBits codes that yield nothing, then the row.
    private static byte[] PaddedStrips(int strips, int padding)
    {
        byte[] row = [.. Enumerable.Repeat((byte)0x80, padding), 0xF9, 200];
        return TiffFiles.WithData(false, row, start =>
        [
            new(TiffFiles.Width, TiffFiles.Short, 8), new(TiffFiles.Length, TiffFiles.Long, (uint)strips), new(TiffFiles.Bits, TiffFiles.Short, 8),
            new(TiffFiles.Compression, TiffFiles.Short, 32773), new(TiffFiles.Photometric, TiffFiles.Short, 1),
            new(TiffFiles.StripOffsets, TiffFiles.Long, [.. Enumerable.Repeat(start, strips)]), new(TiffFiles.Samples, TiffFiles.Short, 1),
            new(TiffFiles.RowsPerStrip, TiffFiles.Short, 1), new(TiffFiles.StripByteCounts, TiffFiles.Long, [.. Enumerable.Repeat((uint)row.Length, strips)]),
        ]);
    }

    [Fact]
    public async Task DecodeAsync_TiffWhoseStripsShareTheirBytesWithinTheBound_DecodesAsync()
    {
        using var image = await DecodeAsync(PaddedStrips(64, 1000));

        image.Size.Should().Be(new PixelSize(8, 64));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 7, 63), 200, 200, 200);
    }

    [Fact]
    public Task DecodeAsync_TiffWhoseStripsShareTooManyBytes_ThrowsUnreadableWithoutDecodingAsync()
        => ShouldBeRefusedAsync(PaddedStrips(10_000, 899_998),
            "Decoding the TIFF goes through 9000000000 pixels or bytes, more than the 5000000000 the Worker decodes.");

    // A 16 pixels wide light grey picture whose tiles, 16 rows each, are all the same PackBits runs of 128 pixels.
    private static byte[] WideTiles(int tiles, int tileWidth)
    {
        byte[] tile = [.. Enumerable.Repeat<byte[]>([0x81, 200], tileWidth * 16 / 128).SelectMany(run => run)];
        return TiffFiles.WithData(false, tile, start =>
        [
            new(TiffFiles.Width, TiffFiles.Short, 16), new(TiffFiles.Length, TiffFiles.Long, (uint)tiles * 16), new(TiffFiles.Bits, TiffFiles.Short, 8),
            new(TiffFiles.Compression, TiffFiles.Short, 32773), new(TiffFiles.Photometric, TiffFiles.Short, 1), new(TiffFiles.Samples, TiffFiles.Short, 1),
            new(TiffFiles.TileWidth, TiffFiles.Long, (uint)tileWidth), new(TiffFiles.TileLength, TiffFiles.Short, 16),
            new(TiffFiles.TileOffsets, TiffFiles.Long, [.. Enumerable.Repeat(start, tiles)]),
            new(TiffFiles.TileByteCounts, TiffFiles.Long, [.. Enumerable.Repeat((uint)tile.Length, tiles)]),
        ]);
    }

    [Fact]
    public async Task DecodeAsync_TiffWhoseTilesAreWiderThanThePictureWithinTheBound_DecodesAsync()
    {
        using var image = await DecodeAsync(WideTiles(4, 1024));

        image.Size.Should().Be(new PixelSize(16, 64));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 15, 63), 200, 200, 200);
    }

    [Fact]
    public Task DecodeAsync_TiffWhoseTilesHoldTooManyPixels_ThrowsUnreadableWithoutDecodingAsync()
        => ShouldBeRefusedAsync(WideTiles(5_000, 64_000),
            "Decoding the TIFF goes through 5120000000 pixels or bytes, more than the 5000000000 the Worker decodes.");

    [Theory]
    [InlineData("Read error on strip 5; got 5868 bytes, expected 7800. `TIFFFillStrip' @ error/tiff.c/TIFFErrors/571", true)]
    [InlineData("Requested memory size for StripArray of 80000 is greater than filesize 5868. Memory not allocated. `allocChoppedUpStripArrays' @ error/tiff.c/TIFFErrors/571", true)]
    [InlineData("Out of memory reading of \"Compression\". `TIFFReadDirEntryOutputErr' @ error/tiff.c/TIFFErrors/571", true)]
    [InlineData("Error in ZSTD_decompressStream(): Frame requires too much memory for decoding. `ZSTDDecode' @ error/tiff.c/TIFFErrors/571", true)]
    [InlineData("Failed to allocate space for list of custom values. `TIFFReadDirectory' @ error/tiff.c/TIFFErrors/571", false)]
    [InlineData("Out of memory (TIFF structure). `TIFFClientOpen' @ error/tiff.c/TIFFErrors/571", false)]
    [InlineData("No space for LogLuv state block. `LogLuvInitState' @ error/tiff.c/TIFFErrors/571", false)]
    public void BlamesTheFile_CoderError_UnlessMemoryRanOut(string message, bool blamed)
        => MagickImageDecoder.BlamesTheFile(new MagickCoderErrorException(message)).Should().Be(blamed);

    [Fact]
    public void BlamesTheFile_ResourceLimitError_IsNotTheFiles()
        => MagickImageDecoder.BlamesTheFile(new MagickResourceLimitErrorException("cache resources exhausted")).Should().BeFalse();

    [Theory]
    [InlineData("NegativeOrZeroImageSize `AVIF:/tmp/magick-a' @ error/constitute.c/ReadImageInternal/792", true)]
    [InlineData("UnableToCreateColorTransform `icc' @ error/profile.c/ProfileImage/1457", false)]
    public void BlamesTheFile_ImageError_OnlyForASizeOfNothing(string message, bool blamed)
        => MagickImageDecoder.BlamesTheFile(new MagickImageErrorException(message)).Should().Be(blamed);

    [Theory]
    [InlineData("ColorspaceColorProfileMismatch `icc' @ error/profile.c/ProfileImage/1102", true)]
    [InlineData("UnableToCreateColorTransform `icc' @ error/profile.c/ProfileImage/1457", true)]
    [InlineData("NegativeOrZeroImageSize `' @ error/image.c/SetImageExtent/2690", false)]
    public void BlamesTheProfile_OnlyForAProfileThatCannotBeApplied(string message, bool blamed)
        => MagickImageDecoder.BlamesTheProfile(new MagickImageErrorException(message)).Should().Be(blamed);

    [Fact]
    public Task DecodeAsync_TiffTagWithADamagedCount_ThrowsUnreadableAsync()
        => ShouldBeBlamedAsync(
            Patched(RgbTiff(8), tiff => BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(TiffEntry(tiff, 259) + 4), 0x20000000)),
            "Out of memory reading of \"Compression\"*");

    [Fact]
    public async Task DecodeAsync_ZstdTiffWithADamagedWindowSize_ThrowsUnreadableAsync()
    {
        using var source = new MagickImage(new MagickColor("#A07050"), 8, 8);
        source.Settings.Compression = CompressionMethod.Zstd;
        var tiff = Patched(source.ToByteArray(MagickFormat.Tiff), b => b[b.AsSpan().IndexOf(Convert.FromHexString("28B52FFD")) + 5] = 0xFF);

        await ShouldBeBlamedAsync(tiff, "*Frame requires too much memory for decoding*");
    }

    [Fact]
    public Task DecodeAsync_AvifWhosePictureHasNoSize_ThrowsUnreadableAsync()
        => ShouldBeBlamedAsync(Patched(EmbeddedFixtures.Read("exif-image.avif"), b => b[328] = 0), "NegativeOrZeroImageSize*");

    private static async Task ShouldBeBlamedAsync(byte[] original, string message)
    {
        var act = () => DecodeAsync(original);

        (await act.Should().ThrowAsync<UnreadableImageException>().WithMessage(message)).Which.InnerException.Should().NotBeNull();
    }

    [Theory]
    [InlineData("FFD8FFD9")]
    [InlineData("FFD800FFD9")]
    [InlineData("89504E470D0A1A0A0000000049454E44AE426082")]
    [InlineData("474946383961010001000000003B")]
    [InlineData("424D0600000000")]
    [InlineData("49492A0000000000")]
    [InlineData("524946460400000057454250")]
    [InlineData("524946460000000057454250565038580A0000000200000007000007000000000000")]
    public async Task DecodeAsync_WholeFileWhoseContentIsBroken_ThrowsUnreadableAsync(string hex)
    {
        var act = () => DecodeAsync(Convert.FromHexString(hex));

        var thrown = (await act.Should().ThrowAsync<UnreadableImageException>()).Which;
        thrown.InnerException.Should().BeAssignableTo<MagickException>()
            .Which.Message.Should().Be(thrown.Message);
    }

    public static TheoryData<ushort, bool, Corner> Orientations() => new()
    {
        { 1, false, Corner.TopLeft },
        { 2, false, Corner.TopRight },
        { 3, false, Corner.BottomRight },
        { 4, false, Corner.BottomLeft },
        { 5, true, Corner.TopLeft },
        { 6, true, Corner.TopRight },
        { 7, true, Corner.BottomRight },
        { 8, true, Corner.BottomLeft },
    };

    [Theory]
    [MemberData(nameof(Orientations))]
    public async Task DecodeAsync_JpegWithExifOrientation_TurnsItUprightOnceAsync(ushort orientation, bool portrait, Corner marker)
    {
        using var image = await DecodeAsync(TestImages.MarkedJpegWithOrientation(orientation, 40, 20));

        image.Size.Should().Be(portrait ? new PixelSize(20, 40) : new PixelSize(40, 20));
        TestImages.MarkedCorner(image.Pixels).Should().Be(marker);
        image.Pixels.ProfileNames.Should().NotContain("exif");
    }

    [Fact]
    public async Task DecodeAsync_IphoneHeic_KeepsOnlyItsColourProfileAsync()
    {
        using var image = await DecodeAsync(EmbeddedFixtures.Read("iphone-4732.heic"));

        image.Pixels.ProfileNames.Should().Equal("icc");
        image.Pixels.GetColorProfile()!.ToByteArray().Should().HaveCount(536);
    }

    [Theory]
    [InlineData("heif-irot90-imir0.heic")]
    [InlineData("heif-imir0-irot90.heic")]
    [InlineData("heif-irot180-imir1.heic")]
    [InlineData("avif-alpha-irot90.avif")]
    [InlineData("avif-clap-irot90-imir1.avif")]
    [InlineData("exif-image.avif")]
    public async Task DecodeAsync_TurnedOrMirroredHeif_CarriesNoExifAsync(string fixture)
    {
        using var image = await DecodeAsync(EmbeddedFixtures.Read(fixture));

        image.Pixels.ProfileNames.Should().NotContain("exif");
    }

    [Fact]
    public async Task DecodeAsync_RgbJpegWithAProfile_CarriesTheProfileWithoutApplyingItAsync()
    {
        using var source = new MagickImage(new MagickColor("#3060C0"), 8, 8);
        source.SetProfile(ColorProfiles.AdobeRGB1998);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Make, "Anichron");
        source.SetProfile(exif);
        source.SetProfile(new XmpProfile("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"/>"u8.ToArray()));
        source.Quality = 100;

        using var image = await DecodeAsync(source.ToByteArray(MagickFormat.Jpeg));

        image.Pixels.ProfileNames.Should().Equal("icc");
        image.Pixels.GetColorProfile()!.ToByteArray().Should().Equal(ColorProfiles.AdobeRGB1998.ToByteArray());
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0x30, 0x60, 0xC0);
    }

    private static byte[] CmykJpeg(bool tagged, uint width = 8, uint height = 8)
    {
        using var source = new MagickImage(new MagickColor("#A07050"), width, height);
        source.TransformColorSpace(ColorProfiles.SRGB, tagged ? ColorProfiles.CoatedFOGRA39 : ColorProfiles.USWebCoatedSWOP);
        if (!tagged)
            source.RemoveProfile("icc");
        source.Quality = 100;
        return source.ToByteArray(MagickFormat.Jpeg);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DecodeAsync_CmykJpeg_ComesOutInSrgbWithoutAProfileAsync(bool tagged)
    {
        using var image = await DecodeAsync(CmykJpeg(tagged));

        image.Pixels.ColorSpace.Should().Be(ColorSpace.sRGB);
        image.Pixels.ProfileNames.Should().BeEmpty();
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0xA0, 0x70, 0x50);
    }

    // ==========================================================================
    // A colour profile that cannot be applied
    // ==========================================================================

    private static byte[] RgbJpeg()
    {
        using var source = new MagickImage(new MagickColor("#3060C0"), 8, 8);
        source.SetProfile(ColorProfiles.AdobeRGB1998);
        source.Quality = 100;
        return source.ToByteArray(MagickFormat.Jpeg);
    }

    private static byte[] WithProfilePart(byte[] jpeg, int offset, ReadOnlySpan<byte> part)
    {
        var profile = jpeg.AsSpan().IndexOf("ICC_PROFILE\0"u8) + 14;
        part.CopyTo(jpeg.AsSpan(profile + offset));
        return jpeg;
    }

    [Theory]
    [InlineData(36, "none")]
    [InlineData(12, "link")]
    public async Task DecodeAsync_RgbJpegWhoseProfileCannotBeApplied_DecodesWithoutAProfileAsync(int offset, string part)
    {
        var jpeg = WithProfilePart(RgbJpeg(), offset, Encoding.ASCII.GetBytes(part));

        using var image = await DecodeAsync(jpeg);

        image.Pixels.ProfileNames.Should().BeEmpty();
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0x30, 0x60, 0xC0);
    }

    [Theory]
    [InlineData(16, "4CLR")]
    [InlineData(16, "none")]
    [InlineData(36, "none")]
    [InlineData(128, "\0\0\0\0")]
    public async Task DecodeAsync_CmykJpegWhoseProfileCannotBeApplied_ComesOutInSrgbAsOneWithoutAProfileAsync(int offset, string part)
    {
        var jpeg = WithProfilePart(CmykJpeg(tagged: true), offset, Encoding.ASCII.GetBytes(part));
        using var untagged = new MagickImage(CmykJpeg(tagged: true));
        untagged.RemoveProfile("icc");

        using var image = await DecodeAsync(jpeg);
        using var expected = await DecodeAsync(untagged.ToByteArray(MagickFormat.Jpeg));

        image.Pixels.ColorSpace.Should().Be(ColorSpace.sRGB);
        image.Pixels.ProfileNames.Should().BeEmpty();
        var colour = TestImages.ColourAt(expected.Pixels, 4, 4);
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), colour.R, colour.G, colour.B);
    }

    [Theory]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.Tiff)]
    public async Task DecodeAsync_CmykPictureWithAnRgbProfile_ComesOutInSrgbAsOneWithoutAProfileAsync(MagickFormat format)
    {
        using var source = new MagickImage(CmykJpeg(tagged: false));
        source.SetProfile(ColorProfiles.AdobeRGB1998);
        source.ColorSpace.Should().Be(ColorSpace.CMYK);
        source.Quality = 100;
        var original = source.ToByteArray(format);
        using var stored = new MagickImage(original);
        stored.GetColorProfile()!.ColorSpace.Should().Be(ColorSpace.sRGB);

        using var image = await DecodeAsync(original);

        image.Pixels.ColorSpace.Should().Be(ColorSpace.sRGB);
        image.Pixels.ProfileNames.Should().BeEmpty();
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0xA0, 0x70, 0x50);
    }

    [Fact]
    public void Upright_FileItCannotRead_DisposesTheImage()
    {
        var empty = new MagickImage();

        var act = () => MagickImageDecoder.Upright(new UprightImage(empty), new BarePicture([1, 2]), new MagickReadSettings());

        act.Should().Throw<MagickException>();
        FluentActions.Invoking(() => empty.Width).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public async Task DecodeAsync_PngWithTransparency_FlattensItOntoWhiteAsync()
    {
        using var source = new MagickImage(MagickColors.Transparent, 4, 4);

        using var image = await DecodeAsync(source.ToByteArray(MagickFormat.Png));

        image.Pixels.HasAlpha.Should().BeFalse();
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 2, 2), 0xFF, 0xFF, 0xFF);
    }

    [Theory]
    [InlineData(MagickFormat.Gif)]
    [InlineData(MagickFormat.Tiff)]
    public async Task DecodeAsync_SeveralFrames_KeepsOnlyTheFirstAsync(MagickFormat format)
    {
        using var frames = new MagickImageCollection
        {
            new MagickImage(MagickColors.Red, 4, 4),
            new MagickImage(MagickColors.Blue, 6, 6),
        };

        using var image = await DecodeAsync(frames.ToByteArray(format));

        image.Size.Should().Be(new PixelSize(4, 4));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 2, 2), 0xFF, 0x00, 0x00);
    }

    private static byte[] AnimatedWebpWithABrokenSecondFrame()
    {
        using var frames = new MagickImageCollection
        {
            new MagickImage(MagickColors.Red, 8, 8) { AnimationDelay = 10 },
            new MagickImage(MagickColors.Blue, 8, 8) { AnimationDelay = 10 },
        };
        foreach (var frame in frames)
            frame.Settings.SetDefine(MagickFormat.WebP, "lossless", "true");
        return Patched(frames.ToByteArray(MagickFormat.WebP), webp =>
        {
            var bitstream = webp.AsSpan().LastIndexOf("VP8L"u8);
            webp.AsSpan(bitstream + 13).Fill(0xFF);
        });
    }

    private static byte[] WithEveryFrameInsideTheFirst(byte[] webp)
        => Patched(webp, b =>
        {
            var first = b.AsSpan().IndexOf("ANMF"u8);
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(first + 4), b.Length - first - 8);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_AnimatedWebp_DecodesOnlyItsFirstFrameAsync(bool nested)
    {
        var webp = nested ? WithEveryFrameInsideTheFirst(AnimatedWebpWithABrokenSecondFrame()) : AnimatedWebpWithABrokenSecondFrame();

        using var image = await DecodeAsync(webp);

        image.Size.Should().Be(new PixelSize(8, 8));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0xFF, 0x00, 0x00);
    }

    [Fact]
    public async Task DecodeAsync_AnimatedWebpWhoseFirstFrameIsPartOfTheCanvas_DecodesTheCanvasAsync()
    {
        var webp = Patched(AnimatedWebpWithABrokenSecondFrame(), b =>
        {
            var canvas = b.AsSpan().IndexOf("VP8X"u8) + 12;
            b[canvas] = 19;
            b[canvas + 3] = 9;
        });

        using var image = await DecodeAsync(webp);

        image.Size.Should().Be(new PixelSize(20, 10));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0xFF, 0x00, 0x00);
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 15, 4), 0x00, 0x00, 0x00);
    }

    [Fact]
    public async Task DecodeAsync_JpegThatLibjpegWarnsAbout_StillDecodesAsync()
    {
        using var source = new MagickImage(MagickColors.Red, 8, 8);
        var jpeg = source.ToByteArray(MagickFormat.Jpeg);
        var quantisationTable = jpeg.AsSpan().IndexOf([(byte)0xFF, (byte)0xDB]);
        byte[] extraneous = [.. jpeg[..quantisationTable], 0x00, 0x00, .. jpeg[quantisationTable..]];

        using var image = await DecodeAsync(extraneous);

        image.Size.Should().Be(new PixelSize(8, 8));
    }

    // ==========================================================================
    // Scaled JPEG decode
    // ==========================================================================

    public static TheoryData<ushort, uint, uint, string, int, int> ScaledJpegs() => new()
    {
        // 960x640: the preview needs 200x133; 1/8 is 120x80, 2/8 is 240x160.
        { 1, 960, 640, "preview", 240, 160 },
        { 1, 960, 640, "thumbnail preview", 240, 160 },
        { 1, 960, 640, "preview thumbnail", 240, 160 },
        // Turned: stored 960x640, upright 640x960.
        { 6, 960, 640, "thumbnail preview", 160, 240 },
        { 8, 960, 640, "preview thumbnail", 160, 240 },
        // A panorama: the thumbnail needs 360x30, the preview 200x17; 3/8 is 450x38.
        { 1, 1200, 100, "preview thumbnail", 450, 38 },
        { 1, 1200, 100, "thumbnail preview", 450, 38 },
        { 1, 1200, 100, "preview", 300, 25 },
        { 6, 1200, 100, "preview thumbnail", 38, 450 },
        // A tall stored panorama.
        { 1, 100, 1200, "thumbnail preview", 38, 450 },
        // One bound large enough for every pixel.
        { 1, 960, 640, "thumbnail every-pixel", 960, 640 },
    };

    [Theory]
    [MemberData(nameof(ScaledJpegs))]
    public async Task DecodeAsync_LargeJpegWithBounds_DecodesAtTheSmallestEighthCoveringThemAsync(
        ushort orientation, uint width, uint height, string bounds, int expectedWidth, int expectedHeight)
    {
        using var image = await DecodeAsync(TestImages.MarkedJpegWithOrientation(orientation, width, height), Named(bounds));

        image.Size.Should().Be(new PixelSize(expectedWidth, expectedHeight));
    }

    [Theory]
    [InlineData(1, false, Corner.TopLeft)]
    [InlineData(6, true, Corner.TopRight)]
    [InlineData(7, true, Corner.BottomRight)]
    public async Task DecodeAsync_LargeJpegWithBounds_IsStillTurnedUprightAsync(ushort orientation, bool portrait, Corner marker)
    {
        using var image = await DecodeAsync(TestImages.MarkedJpegWithOrientation(orientation, 960, 640), Preview);

        image.Size.Should().Be(portrait ? new PixelSize(160, 240) : new PixelSize(240, 160));
        TestImages.MarkedCorner(image.Pixels).Should().Be(marker);
        image.Pixels.ProfileNames.Should().NotContain("exif");
    }

    [Fact]
    public async Task DecodeAsync_JpegSmallerThanEveryBound_DecodesAtItsSizeAsync()
    {
        using var image = await DecodeAsync(TestImages.MarkedJpegWithOrientation(1, 32, 16), Thumbnail, Preview);

        image.Size.Should().Be(new PixelSize(32, 16));
    }

    [Fact]
    public async Task DecodeAsync_LargeJpegWithoutBounds_DecodesAtItsSizeAsync()
    {
        using var image = await DecodeAsync(TestImages.MarkedJpegWithOrientation(1, 960, 640));

        image.Size.Should().Be(new PixelSize(960, 640));
    }

    [Theory]
    [InlineData(MagickFormat.Png)]
    [InlineData(MagickFormat.WebP)]
    public async Task DecodeAsync_LargeNonJpegWithBounds_DecodesAtItsSizeAsync(MagickFormat format)
    {
        using var source = TestImages.Marked(960, 640);

        using var image = await DecodeAsync(source.ToByteArray(format), Thumbnail, Preview);

        image.Size.Should().Be(new PixelSize(960, 640));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DecodeAsync_LargeCmykJpegWithBounds_ComesOutInSrgbWithoutAProfileAsync(bool tagged)
    {
        using var image = await DecodeAsync(CmykJpeg(tagged, 960, 640), Preview);

        image.Size.Should().Be(new PixelSize(240, 160));
        image.Pixels.ColorSpace.Should().Be(ColorSpace.sRGB);
        image.Pixels.ProfileNames.Should().BeEmpty();
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0xA0, 0x70, 0x50);
    }

    [Fact]
    public async Task DecodeAsync_TruncatedJpegWithBounds_ThrowsThatItsDataIsIncompleteAsync()
    {
        var original = TestImages.MarkedJpegWithOrientation(1, 960, 640);

        var act = () => DecodeAsync(original[..(original.Length / 2)], Preview);

        await act.Should().ThrowAsync<IncompleteImageException>();
    }

    [Theory]
    [InlineData("FFD8FFD9")]
    [InlineData("FFD800FFD9")]
    public async Task DecodeAsync_BrokenJpegWithBounds_ThrowsUnreadableAsync(string hex)
    {
        var act = () => DecodeAsync(Convert.FromHexString(hex), Preview);

        var thrown = (await act.Should().ThrowAsync<UnreadableImageException>()).Which;
        thrown.InnerException.Should().BeAssignableTo<MagickException>()
            .Which.Message.Should().Be(thrown.Message);
    }

    // ==========================================================================
    // Metadata
    // ==========================================================================

    private static byte[] WithMetadata(MagickFormat format, uint width, uint height, ushort orientation = 6)
    {
        using var image = TestImages.Marked(width, height);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, orientation);
        exif.SetValue(ExifTag.Make, "camera");
        image.SetProfile(exif);
        image.SetProfile(new XmpProfile(Encoding.ASCII.GetBytes(PngParts.Xmp(orientation))));
        image.SetProfile(ColorProfiles.AppleRGB);
        image.SetArtifact("tiff:artist", "alice");
        image.Orientation = (Orientation)orientation;
        return image.ToByteArray(format);
    }

    private static string[] MetadataOf(IMagickImage<byte> image)
        => [.. image.AttributeNames.Where(name => name.StartsWith("exif:", StringComparison.Ordinal) || name.StartsWith("xmp:", StringComparison.Ordinal) || name is "tiff:Orientation" or "tiff:artist")];

    [Theory]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.Png)]
    [InlineData(MagickFormat.WebP)]
    [InlineData(MagickFormat.Tiff)]
    [InlineData(MagickFormat.Avif)]
    public async Task DecodeAsync_PictureWithMetadata_HandsMagickOnlyItsProfileAndTurnsItOnceAsync(MagickFormat format)
    {
        var original = WithMetadata(format, 64, 32);
        using var untouched = new MagickImage(original, format);
        MetadataOf(untouched).Should().NotBeEmpty();

        using var image = await DecodeAsync(original);

        MetadataOf(image.Pixels).Should().BeEmpty();
        image.Pixels.ProfileNames.Should().BeEquivalentTo("icc");
        image.Size.Should().Be(new PixelSize(32, 64));
        TestImages.MarkedCorner(image.Pixels).Should().Be(Corner.TopRight);
    }

    [Theory]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.WebP)]
    public async Task DecodeAsync_OrientationOfNoMeaning_LeavesThePictureAsItIsAsync(MagickFormat format)
    {
        using var image = await DecodeAsync(WithMetadata(format, 64, 32, orientation: 9));

        image.Size.Should().Be(new PixelSize(64, 32));
        TestImages.MarkedCorner(image.Pixels).Should().Be(Corner.TopLeft);
    }

    private static byte[] WithPhotoshopProfile(byte[] jpeg, byte[] profile)
    {
        byte[] block = [.. "Photoshop 3.0\0"u8, .. PngParts.Photoshop(1039, profile)];
        return [.. jpeg[..2], 0xFF, 0xED, (byte)((block.Length + 2) >> 8), (byte)(block.Length + 2), .. block, .. jpeg[2..]];
    }

    [Fact]
    public async Task DecodeAsync_PhotoshopBlockWhoseProfileCannotBeApplied_DecodesWithoutAProfileAsync()
    {
        using var source = new MagickImage(new MagickColor("#3060C0"), 8, 8) { Quality = 100 };
        var profile = ColorProfiles.AdobeRGB1998.ToByteArray();
        "none"u8.CopyTo(profile.AsSpan(36));

        using var image = await DecodeAsync(WithPhotoshopProfile(source.ToByteArray(MagickFormat.Jpeg), profile));

        image.Pixels.ProfileNames.Should().BeEmpty();
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0x30, 0x60, 0xC0);
    }

    [Theory]
    [InlineData(false, "Adobe RGB (1998)")]
    [InlineData(true, "Apple RGB")]
    public async Task DecodeAsync_ColourProfileInAPhotoshopBlock_IsCarriedUnlessThePictureHasItsOwnAsync(bool ownProfile, string expected)
    {
        using var source = TestImages.Marked(16, 8);
        if (ownProfile)
            source.SetProfile(ColorProfiles.AppleRGB);
        var plain = source.ToByteArray(MagickFormat.Jpeg);
        var original = WithPhotoshopProfile(plain, ColorProfiles.AdobeRGB1998.ToByteArray());

        using var image = await DecodeAsync(original);

        image.Pixels.GetColorProfile()!.Description.Should().Be(expected);
    }

    [Fact]
    public async Task DecodeAsync_GifWithXmp_HandsMagickNoneOfItAsync()
    {
        using var source = TestImages.Marked(16, 8);
        var plain = source.ToByteArray(MagickFormat.Gif);
        var firstBlock = 13 + (3 * (2 << (plain[10] & 0x07)));
        byte[] resource = [.. PngParts.Photoshop(1060, Encoding.ASCII.GetBytes(PngParts.Xmp(6).PadRight(400)))];
        byte[] extension = [0x21, 0xFF, 11, .. "MGK8BIM0000"u8, .. resource.Chunk(255).SelectMany(block => (byte[])[(byte)block.Length, .. block]), 0];
        byte[] original = [.. plain[..firstBlock], .. extension, .. plain[firstBlock..]];
        using var untouched = new MagickImage(original, MagickFormat.Gif);
        untouched.ProfileNames.Should().NotBeEmpty();

        using var image = await DecodeAsync(original);

        MetadataOf(image.Pixels).Should().BeEmpty();
        TestImages.MarkedCorner(image.Pixels).Should().Be(Corner.TopLeft);
    }

    // ==========================================================================
    // A PNG's text
    // ==========================================================================

    private static byte[] PlainPng(uint width = 12, uint height = 8)
    {
        using var source = new MagickImage(new MagickColor("#A0705080"), width, height);
        source.Strip();
        return source.ToByteArray(MagickFormat.Png32);
    }

    private static byte[] PngWith(bool afterPixels, params byte[][] chunks)
        => afterPixels ? PngParts.WithAfterPixels(PlainPng(), chunks) : PngParts.WithBeforePixels(PlainPng(), chunks);

    private static string? TextChunksMagickSaw(UprightImage image) => image.Pixels.GetAttribute("png:text");

    [Theory]
    [InlineData("Comment {0}", false)]
    [InlineData("Comment {0}", true)]
    [InlineData("Raw profile type {0}", false)]
    [InlineData("Raw profile type {0}", true)]
    public async Task DecodeAsync_PngWithManyLargeTexts_HandsMagickNoneOfThemAsync(string keyword, bool afterPixels)
    {
        var text = new string('A', 5_000_000);
        byte[][] chunks = [.. Enumerable.Range(0, 10).Select(i => PngParts.CompressedText(keyword.Replace("{0}", $"{i}", StringComparison.Ordinal), text))];

        using var image = await DecodeAsync(PngWith(afterPixels, chunks), Preview);

        TextChunksMagickSaw(image).Should().BeNull();
        image.Size.Should().Be(new PixelSize(12, 8));
    }

    [Theory]
    [InlineData("exif", false)]
    [InlineData("exif", true)]
    [InlineData("APP1", false)]
    public async Task DecodeAsync_PngWithItsExifInText_IsTurnedUprightAsync(string type, bool afterPixels)
    {
        var exif = PngParts.CompressedText($"Raw profile type {type}", PngParts.RawProfile("exif", PngParts.ExifOrientation(6)));

        using var image = await DecodeAsync(PngWith(afterPixels, PngParts.Text("Software", "a"), exif, PngParts.Text("Comment", "b")), Preview);

        TextChunksMagickSaw(image).Should().BeNull();
        image.Size.Should().Be(new PixelSize(8, 12));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0xCF, 0xB7, 0xA7);
    }

    private static byte[] OrientationText(string kind) => kind switch
    {
        "exif property" => PngParts.Text("exif:Orientation", "6"),
        "tiff property" => PngParts.Text("tiff:Orientation", "6"),
        "international property" => PngParts.InternationalText("exif:Orientation", "6"),
        "xmp" => PngParts.InternationalText("XML:com.adobe.xmp", PngParts.Xmp(6)),
        "raw xmp" => PngParts.CompressedText("Raw profile type xmp", PngParts.RawProfile("xmp", Encoding.ASCII.GetBytes(PngParts.Xmp(6)))),
        "photoshop" => PngParts.CompressedText("Raw profile type 8bim", PngParts.RawProfile("8bim", PngParts.Photoshop(1058, PngParts.ExifOrientation(6)[6..]))),
        _ => throw new InvalidOperationException($"Not a kind: {kind}."),
    };

    [Theory]
    [InlineData("exif property")]
    [InlineData("tiff property")]
    [InlineData("international property")]
    [InlineData("xmp")]
    [InlineData("raw xmp")]
    [InlineData("photoshop")]
    public async Task DecodeAsync_PngWithItsOrientationInText_IsTurnedUprightAsync(string kind)
    {
        using var image = await DecodeAsync(PngWith(false, OrientationText(kind)), Preview);

        image.Size.Should().Be(new PixelSize(8, 12));
    }

    [Theory]
    [InlineData("icc")]
    [InlineData("icm")]
    public async Task DecodeAsync_PngWithItsColourProfileInText_CarriesTheProfileAsync(string type)
    {
        var profile = ColorProfiles.AdobeRGB1998.ToByteArray();

        using var image = await DecodeAsync(PngWith(false, PngParts.CompressedText($"Raw profile type {type}", PngParts.RawProfile(type, profile))), Preview);

        image.Pixels.GetColorProfile()!.ToByteArray().Should().Equal(profile);
    }

    // ==========================================================================
    // Pixel budget
    // ==========================================================================

    private static byte[] DeclaringTooMuch(string kind) => kind switch
    {
        "jpeg" => JpegDeclaring(50000, 50000),
        "png" => [.. Convert.FromHexString("89504E470D0A1A0A0000000D49484452000061A90000271008020000007932862F"), .. EmbeddedFixtures.Read("exif-image.png")[33..]],
        "gif" => Convert.FromHexString("474946383961FFFFFFFF800000000000FFFFFF2C00000000FFFFFFFF0002024401003B"),
        "webp" => Convert.FromHexString("524946461A000000574542505650384C0D0000002FFFFFFF0F000000000000000000"),
        "bmp" => Patched(EmbeddedFixtures.Read("exif-image.bmp"), b =>
        {
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(18), 50000);
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(22), 50000);
        }),
        "tiff" => TiffDeclaring(25001, 10000),
        "tiff-tile" => Convert.FromHexString("49492A00080000000A000001030001000000080000000101030001000000080000000201030001000000080000000301030001000000010000000601030001000000010000001501030001000000010000004201040001000000903E00004301040001000000903E0000440104000100000086000000450104000100000008000000000000000000000000000000"),
        "heic" => WithEveryCodedSize("exif-image.heif", 30000, 30000),
        "avif" => WithEveryCodedSize("exif-image.avif", 30000, 30000),
        "avif-grid" => WithEveryCodedSize("avif-grid.avif", 30000, 30000),
        "avif-grid-canvas" => Patched(EmbeddedFixtures.Read("avif-grid.avif"), b =>
            Convert.FromHexString("C350C350").CopyTo(b, b.AsSpan().IndexOf(Convert.FromHexString("0000040004000302")) + 4)),
        "avif-cropped" => WithEveryCodedSize("avif-clap-irot90-imir1.avif", 30000, 30000),
        _ => throw new InvalidOperationException($"Not a kind: {kind}."),
    };

    private static byte[] Patched(byte[] original, Action<byte[]> patch)
    {
        patch(original);
        return original;
    }

    private static byte[] JpegDeclaring(ushort width, ushort height)
    {
        using var source = new MagickImage(MagickColors.Red, 8, 8);
        return Patched(source.ToByteArray(MagickFormat.Jpeg), jpeg =>
        {
            var frame = jpeg.AsSpan().IndexOf([(byte)0xFF, (byte)0xC0]);
            BinaryPrimitives.WriteUInt16BigEndian(jpeg.AsSpan(frame + 5), height);
            BinaryPrimitives.WriteUInt16BigEndian(jpeg.AsSpan(frame + 7), width);
        });
    }

    private static byte[] TiffDeclaring(ushort width, ushort height)
    {
        using var source = new MagickImage(MagickColors.Red, 3, 2);
        source.Settings.SetDefine(MagickFormat.Tiff, "endian", "lsb");
        return Patched(source.ToByteArray(MagickFormat.Tiff), tiff =>
        {
            var directory = (int)BinaryPrimitives.ReadUInt32LittleEndian(tiff.AsSpan(4));
            for (var entry = directory + 2; entry < directory + 2 + (12 * tiff[directory]); entry += 12)
            {
                var tag = BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(entry));
                if (tag is 256 or 257)
                    BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(entry + 8), tag == 256 ? width : height);
            }
        });
    }

    private static byte[] WithEveryCodedSize(string fixture, uint width, uint height)
        => Patched(EmbeddedFixtures.Read(fixture), heif =>
        {
            for (var at = heif.AsSpan().IndexOf("ispe"u8); at < heif.Length - 16; at++)
            {
                if (!heif.AsSpan(at, 4).SequenceEqual("ispe"u8))
                    continue;
                BinaryPrimitives.WriteUInt32BigEndian(heif.AsSpan(at + 8), width);
                BinaryPrimitives.WriteUInt32BigEndian(heif.AsSpan(at + 12), height);
            }
        });

    [Theory]
    [InlineData("jpeg", 2500000000)]
    [InlineData("png", 250010000)]
    [InlineData("gif", 4294836225)]
    [InlineData("webp", 268435456)]
    [InlineData("bmp", 2500000000)]
    [InlineData("tiff", 250010000)]
    [InlineData("tiff-tile", 256512256)]
    [InlineData("heic", 900000000)]
    [InlineData("avif", 900000000)]
    [InlineData("avif-grid", 900000000)]
    [InlineData("avif-grid-canvas", 2500000000)]
    [InlineData("avif-cropped", 900000000)]
    public async Task DecodeAsync_HeaderDeclaresMoreThanTheBudget_ThrowsUnreadableWithoutDecodingAsync(string kind, long pixels)
    {
        var act = () => DecodeAsync(DeclaringTooMuch(kind), Preview);

        (await act.Should().ThrowAsync<UnreadableImageException>()
            .WithMessage($"The picture declares {pixels} pixels, more than the 250000000 the Worker decodes."))
            .Which.InnerException.Should().BeNull();
    }

    private static async Task ShouldBeRefusedAsync(byte[] original, string message)
    {
        var act = () => DecodeAsync(original, Preview);

        (await act.Should().ThrowAsync<UnreadableImageException>().WithMessage(message)).Which.InnerException.Should().BeNull();
    }

    [Theory]
    [InlineData("iphone-4732.heic")]
    [InlineData("exif-image.heif")]
    [InlineData("avif-grid.avif")]
    [InlineData("avif-clap-irot90-imir1.avif")]
    public Task DecodeAsync_HeifWithABoxSmallerThanItsHeader_ThrowsUnreadableWithoutDecodingAsync(string fixture)
    {
        var heif = EmbeddedFixtures.Read(fixture);
        var afterFileType = (int)BinaryPrimitives.ReadUInt32BigEndian(heif);
        byte[] crafted = [.. heif[..afterFileType], .. SevenByteBox, .. heif[afterFileType..]];

        return ShouldBeRefusedAsync(crafted, SmallerThanItsHeader);
    }

    [Theory]
    [InlineData("exif-image.heif")]
    [InlineData("exif-image.avif")]
    public async Task DecodeAsync_HeifWithABoxEndingAfterTheBoxThatHoldsIt_ThrowsThatItsDataIsIncompleteAsync(string fixture)
    {
        var heif = Patched(EmbeddedFixtures.Read(fixture), b =>
        {
            var properties = b.AsSpan().IndexOf("iprp"u8) - 4;
            BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(properties), (uint)(b.Length - properties));
        });

        var act = () => DecodeAsync(heif, Preview);

        await act.Should().ThrowAsync<IncompleteImageException>();
    }

    [Theory]
    [InlineData("00000018667479706865696300000000686569636D696631")]
    [InlineData("0000001866747970617669660000000061766966 6D696631")]
    public Task DecodeAsync_HeifWithoutAPicture_ThrowsUnreadableWithoutDecodingAsync(string hex)
        => ShouldBeRefusedAsync(Hex(hex), "The HEIF declares no coded size.");

    [Theory]
    [InlineData("exif-image.heif")]
    [InlineData("exif-image.avif")]
    public Task DecodeAsync_HeifWhoseCodedSizeIsNotFound_ThrowsUnreadableWithoutDecodingAsync(string fixture)
    {
        var heif = Patched(EmbeddedFixtures.Read(fixture), b =>
        {
            for (var at = b.AsSpan().IndexOf("ispe"u8); at >= 0; at = b.AsSpan().IndexOf("ispe"u8))
                "free"u8.CopyTo(b.AsSpan(at));
        });

        return ShouldBeRefusedAsync(heif, "The HEIF declares no coded size.");
    }

    [Theory]
    [InlineData("exif-image.heif")]
    [InlineData("exif-image.avif")]
    public Task DecodeAsync_HeifDeclaringMoreItemsThanItsDecoderReads_ThrowsUnreadableWithoutDecodingAsync(string fixture)
    {
        var heif = Patched(EmbeddedFixtures.Read(fixture), b => BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(b.AsSpan().IndexOf("iinf"u8) + 8), 1001));

        return ShouldBeRefusedAsync(heif, "The HEIF lists more than the 1000 items its decoder reads.");
    }

    /// <summary>The picture of <c>exif-image.avif</c>, 60 by 44, and an XMP packet in the compact box that needs no <c>meta</c> box.</summary>
    /// <param name="xmp">The packet.</param>
    private static byte[] MiniBox(byte[] xmp)
    {
        var header = $"00001000 00101000 0 0111011 0101011 00 0 1 00 100 000000000111001 0 {xmp.Length - 1:B20}".Replace(" ", "", StringComparison.Ordinal);
        byte[] bytes = [.. header.Chunk(8).Select(bits => Convert.ToByte(new string(bits).PadRight(8, '0'), 2))];
        return Box("mini", bytes, Hex("81000C00"), EmbeddedFixtures.Read("exif-image.avif")[484..542], xmp);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_HeifWithAMiniBox_ThrowsUnreadableBeforeMagickGetsItsXmpAsync(bool beforeTheMetaBox)
    {
        var decoy = HeifItems.File([new("hvc1", Box("mdat"))], size: (8, 8));
        "mif1avif"u8.CopyTo(decoy.AsSpan(8));
        var at = beforeTheMetaBox ? (int)BinaryPrimitives.ReadUInt32BigEndian(decoy) : decoy.Length;
        byte[] original = [.. decoy[..at], .. MiniBox(Encoding.UTF8.GetBytes(PngParts.Xmp(6))), .. decoy[at..]];
        using var untouched = new MagickImage(original, MagickFormat.Avif);
        untouched.ProfileNames.Should().Contain("xmp");

        await ShouldBeRefusedAsync(original, "The HEIF describes its picture in a mini box, which the Worker does not read.");
    }

    private static byte[] TiffWithSamples(ushort? declared = null)
    {
        using var source = new MagickImage(new MagickColor("#A07050"), 8, 8);
        source.TransformColorSpace(ColorProfiles.SRGB, ColorProfiles.USWebCoatedSWOP);
        source.Alpha(AlphaAction.Opaque);
        source.Settings.SetDefine(MagickFormat.Tiff, "endian", "lsb");
        return Patched(source.ToByteArray(MagickFormat.Tiff), tiff =>
        {
            var samples = TiffEntry(tiff, 277);
            BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(samples + 8)).Should().Be(5);
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(samples + 8), declared ?? 5);
        });
    }

    [Fact]
    public async Task DecodeAsync_CmykTiffWithAlpha_DecodesAsync()
    {
        using var image = await DecodeAsync(TiffWithSamples(), Preview);

        image.Size.Should().Be(new PixelSize(8, 8));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0xA0, 0x70, 0x50);
    }

    [Fact]
    public Task DecodeAsync_TiffWithMoreSamplesThanCmykWithAlpha_ThrowsUnreadableWithoutDecodingAsync()
        => ShouldBeRefusedAsync(TiffWithSamples(6), "The TIFF has 6 samples per pixel, more than the 5 the Worker decodes.");

    // ==========================================================================
    // A TIFF's sample size, and a BMP that holds another picture
    // ==========================================================================

    private static byte[] RgbTiff(uint bits, bool floatingPoint = false, string rowsPerStrip = "8")
    {
        using var source = new MagickImage(new MagickColor("#A07050"), 8, 8) { Depth = bits };
        source.Settings.SetDefine(MagickFormat.Tiff, "endian", "lsb");
        source.Settings.SetDefine(MagickFormat.Tiff, "rows-per-strip", rowsPerStrip);
        if (floatingPoint)
            source.Settings.SetDefine("quantum:format", "floating-point");
        return source.ToByteArray(MagickFormat.Tiff);
    }

    private static int TiffEntry(byte[] tiff, ushort tag)
    {
        var directory = (int)BinaryPrimitives.ReadUInt32LittleEndian(tiff.AsSpan(4));
        return Enumerable.Range(0, tiff[directory])
            .Select(entry => directory + 2 + (12 * entry))
            .Single(entry => BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(entry)) == tag);
    }

    private static int BitsPerSample(byte[] tiff)
        => BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan((int)BinaryPrimitives.ReadUInt32LittleEndian(tiff.AsSpan(TiffEntry(tiff, 258) + 8))));

    [Theory]
    [InlineData(16, false)]
    [InlineData(32, true)]
    public async Task DecodeAsync_TiffWithLargeSamplesWithinTheBound_DecodesAsync(int bits, bool floatingPoint)
    {
        var tiff = RgbTiff((uint)bits, floatingPoint);
        BitsPerSample(tiff).Should().Be(bits);

        using var image = await DecodeAsync(tiff, Preview);

        image.Size.Should().Be(new PixelSize(8, 8));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 4, 4), 0xA0, 0x70, 0x50);
    }

    [Fact]
    public Task DecodeAsync_TiffWhoseStripTakesMoreThanTheBound_ThrowsUnreadableWithoutDecodingAsync()
    {
        var tiff = Patched(RgbTiff(16), b =>
        {
            foreach (var tag in (ushort[])[256, 257, 278])
            {
                BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(TiffEntry(b, tag) + 2), 3);
                BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(TiffEntry(b, tag) + 8), 15000);
            }
        });

        return ShouldBeRefusedAsync(tiff, "A tile or strip of the TIFF takes 1350000000 bytes, more than the 1250000000 the Worker decodes.");
    }

    // ==========================================================================
    // The JPEGs in a TIFF
    // ==========================================================================

    // A grey progressive JPEG whose blocks are all empty.
    private static byte[] GreyJpeg(ushort width, ushort height, int scans)
        => Hex("FFD8 FFDB 0043 00" + string.Concat(Enumerable.Repeat("01", 64))
            + "FFC4 0014 00 01 000000000000000000000000000000 00 FFC4 0014 10 01 000000000000000000000000000000 00"
            + $"FFC2 000B 08 {height:X4} {width:X4} 01 011100 FFDA 0008 01 0100 000000"
            + string.Concat(Enumerable.Repeat("FFDA 0008 01 0100 013F00", scans - 1)) + "FFD9");

    private static byte[] GreyJpegStrips(ushort width, ushort height, ushort rowsPerStrip, byte[] jpeg)
        => JpegStrips(width, height, rowsPerStrip, 1, 1, jpeg);

    private static byte[] JpegStrips(ushort width, ushort height, ushort rowsPerStrip, ushort photometric, ushort samples, byte[] jpeg, uint[]? lengths = null)
    {
        var strips = (height + rowsPerStrip - 1) / rowsPerStrip;
        return TiffFiles.WithData(false, jpeg, start =>
        [
            new(TiffFiles.Width, TiffFiles.Short, width), new(TiffFiles.Length, TiffFiles.Short, height),
            new(TiffFiles.Bits, TiffFiles.Short, [.. Enumerable.Repeat(8u, samples)]),
            new(TiffFiles.Compression, TiffFiles.Short, 7), new(TiffFiles.Photometric, TiffFiles.Short, photometric),
            new(TiffFiles.StripOffsets, TiffFiles.Long, [.. Enumerable.Repeat(start, strips)]), new(TiffFiles.Samples, TiffFiles.Short, samples),
            new(TiffFiles.RowsPerStrip, TiffFiles.Short, rowsPerStrip),
            new(TiffFiles.StripByteCounts, TiffFiles.Long, lengths ?? [.. Enumerable.Repeat((uint)jpeg.Length, strips)]),
        ]);
    }

    [Fact]
    public async Task DecodeAsync_TiffWhoseStripsShareOneProgressiveJpeg_DecodesAsync()
    {
        using var image = await DecodeAsync(GreyJpegStrips(64, 32, 8, GreyJpeg(64, 8, 20)));

        image.Size.Should().Be(new PixelSize(64, 32));
        ShouldBeClose(TestImages.ColourAt(image.Pixels, 60, 30), 128, 128, 128);
    }

    [Fact]
    public Task DecodeAsync_TiffWhoseJpegStripsHaveTooManyScans_ThrowsUnreadableWithoutDecodingAsync()
        => ShouldBeRefusedAsync(GreyJpegStrips(16000, 15000, 1000, GreyJpeg(16000, 1000, 95)),
            "Decoding the TIFF goes through 22800000000 pixels or bytes, more than the 5000000000 the Worker decodes.");

    [Fact]
    public Task DecodeAsync_TiffWhoseOverlappingJpegsHaveNoEnd_ThrowsUnreadableWithoutDecodingAsync()
    {
        byte[] endless = [.. GreyJpeg(64, 8, 1)[..^2], .. new byte[4000]];
        var length = (uint)endless.Length;

        return ShouldBeRefusedAsync(JpegStrips(64, 16, 8, 1, 1, endless, [length, length - 1]),
            "The JPEGs in the TIFF overlap: together they are longer than the file.");
    }

    [Fact]
    public Task DecodeAsync_TiffWhoseLastStripHoldsAJpegOverThePixelBudget_ThrowsUnreadableWithoutDecodingAsync()
        => ShouldBeRefusedAsync(GreyJpegStrips(20000, 8, 8, GreyJpeg(20000, 65000, 1)),
            "The picture declares 1300000000 pixels, more than the 250000000 the Worker decodes.");

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public async Task DecodeAsync_BmpHoldingAnotherPicture_ThrowsUnreadableBeforeAnyCoderAsync(byte compression)
    {
        using var source = new MagickImage(MagickColors.Red, 8, 8);
        var held = source.ToByteArray(compression == 4 ? MagickFormat.Jpeg : MagickFormat.Png);
        byte[] bmp = [.. EmbeddedFixtures.Read("exif-image.bmp")[..54], .. held];
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), bmp.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14), 40);
        bmp[30] = compression;

        await ShouldBeRefusedAsync(bmp, "The file is not in an image format the Worker reads.");
    }

    [Theory]
    [InlineData(25000, 10000, 3125, 1250)]
    [InlineData(16320, 12240, 2040, 1530)]
    public async Task DecodeAsync_JpegWithinTheBudget_DecodesAsync(ushort width, ushort height, int decodedWidth, int decodedHeight)
    {
        using var image = await DecodeAsync(JpegDeclaring(width, height), Preview);

        image.Size.Should().Be(new PixelSize(decodedWidth, decodedHeight));
    }

    [Fact]
    public async Task DecodeAsync_JpegOneColumnOverTheBudget_ThrowsUnreadableAsync()
    {
        var act = () => DecodeAsync(JpegDeclaring(25001, 10000), Preview);

        await act.Should().ThrowAsync<UnreadableImageException>().WithMessage("The picture declares 250010000 pixels*");
    }

    // ==========================================================================
    // Picture memory
    // ==========================================================================

    private const long Allowance = 1_000_000_000;

    private static async Task ShouldReserveUntilDisposedAsync(byte[] original, long bytes, params ProxyBound[] bounds)
    {
        var memory = PictureMemories.Of(Allowance);

        var decoding = new MagickImageDecoder(memory).DecodeAsync(original, bounds, TestContext.Current.CancellationToken);
        decoding.IsCompleted.Should().BeTrue("its estimate fits");
        using (await decoding)
            await memory.ShouldHaveFreeAsync(Allowance - bytes);

        await memory.ShouldHaveFreeAsync(Allowance);
    }

    [Theory]
    [InlineData("burst-4386.jpg", 57_882, 400 * 300 * 9)]
    [InlineData("exif-image.png", 119, 40 * 24 * 12)]
    [InlineData("exif-image.bmp", 2_214, 36 * 20 * 9)]
    [InlineData("exif-image.gif", 946 + 927, 44 * 28 * 6)]
    [InlineData("exif-image.webp", 84, 52 * 30 * 9)]
    [InlineData("iphone-4732.heic", 2_516_054 * 2, 4032 * 3024 * 13)]
    [InlineData("exif-image.avif", 542 * 2, 60 * 44 * 26)]
    public Task DecodeAsync_PictureOfEachFormat_ReservesItsFileAnyBareCopyAndItsPixelsAsync(string fixture, long fileBytes, long pixelBytes)
    {
        var original = EmbeddedFixtures.Read(fixture);

        return ShouldReserveUntilDisposedAsync(original, fileBytes + pixelBytes);
    }

    [Theory]
    [InlineData("mif1", "exif-image.avif", 60 * 44 * 26)]
    [InlineData("heic", "exif-image.avif", 60 * 44 * 26)]
    [InlineData("mif1", "exif-image.heif", 64 * 64 * 13)]
    [InlineData("avif", "exif-image.heif", 64 * 64 * 13)]
    public Task DecodeAsync_HeifOfAnyBrand_ReservesForTheCodecOfItsPictureAsync(string brand, string fixture, long pixelBytes)
    {
        var original = EmbeddedFixtures.Read(fixture);
        Encoding.ASCII.GetBytes(brand).CopyTo(original.AsSpan(8));

        return ShouldReserveUntilDisposedAsync(original, (original.Length * 2) + pixelBytes);
    }

    [Fact]
    public async Task DecodeAsync_ScaledJpeg_ReservesForItsFullSizeAsync()
    {
        using var source = new MagickImage(MagickColors.CornflowerBlue, 960, 640);
        var original = source.ToByteArray(MagickFormat.Jpeg);

        await ShouldReserveUntilDisposedAsync(original, original.Length + (960 * 640 * 9), Thumbnail);
    }

    // A JPEG whose blocks are all empty, its components sampled as "22 11 11" says.
    private static byte[] EmptyJpeg(byte frame, ushort width, ushort height, string sampling, params byte[][] scans)
    {
        var components = sampling.Split(' ');
        byte[] emptyCode = [1, .. new byte[16]];
        return WholeJpeg(
        [
            Segment(0xDB, [0, .. Enumerable.Repeat((byte)1, 64)]), Segment(0xC4, [0x00, .. emptyCode]), Segment(0xC4, [0x10, .. emptyCode]),
            Segment(frame, [8, .. UInt16(height), .. UInt16(width), (byte)components.Length,
                .. components.SelectMany((sampled, index) => (byte[])[(byte)(index + 1), Convert.ToByte(sampled, 16), 0])]),
            .. scans.Select(of => (byte[])[.. Segment(0xDA, [(byte)of.Length, .. of.SelectMany(component => (byte[])[component, 0]), 0, (byte)(frame == 0xC2 ? 0 : 63), 0]), 0]),
        ]);
    }

    // Per pixel: 9 bytes, or 5 and 2 for each sample while its coefficients are held.
    [Theory]
    [InlineData(0xC2, "11 11 11 11", 64 * 48 * 13)]
    [InlineData(0xC2, "11 11 11", 64 * 48 * 11)]
    [InlineData(0xC2, "22 11 11", 64 * 48 * 9)]
    [InlineData(0xC2, "11", 64 * 48 * 9)]
    [InlineData(0xC0, "11 11 11 11", 64 * 48 * 9)]
    [InlineData(0xC0, "11 11 11", 64 * 48 * 9)]
    public Task DecodeAsync_JpegInOneScan_ReservesForTheCoefficientsOfAProgressiveOneAsync(byte frame, string sampling, long pixelBytes)
    {
        var original = EmptyJpeg(frame, 64, 48, sampling, [.. Enumerable.Range(1, sampling.Split(' ').Length).Select(component => (byte)component)]);

        return ShouldReserveUntilDisposedAsync(original, original.Length + pixelBytes);
    }

    [Fact]
    public Task DecodeAsync_BaselineJpegWithAScanForEachComponent_ReservesForItsCoefficientsAsync()
    {
        var original = EmptyJpeg(0xC0, 64, 48, "11 11 11 11", [1], [2], [3], [4]);

        return ShouldReserveUntilDisposedAsync(original, original.Length + (64 * 48 * 13));
    }

    [Fact]
    public async Task DecodeAsync_JpegWithASecondLargerFrame_StillReservesForTheFirstOnesCoefficientsAsync()
    {
        var first = EmptyJpeg(0xC2, 64, 48, "11 11 11 11 11 11 11 11 11 11", [1, 2, 3, 4], [5, 6, 7], [8, 9, 10]);
        byte[] original = [.. first[..^2], .. Segment(0xC2, [8, .. UInt16(1000), .. UInt16(1000), 1, 1, 0x11, 0]), 0xFF, 0xD9];
        var memory = PictureMemories.Of(Allowance);
        using var other = await memory.ReserveAsync(Allowance - (original.Length + (64 * 48 * 25)) + 1, CancellationToken.None);
        using var giveUp = new CancellationTokenSource();

        var decoding = new MagickImageDecoder(memory).DecodeAsync(original, [], giveUp.Token);

        decoding.IsCompleted.Should().BeFalse("one byte less is free than it needs");
        await giveUp.CancelAsync();
    }

    // 2x1 units of 16x16 pixels, each of 4 + 1 + 1 blocks of 128 bytes.
    [Fact]
    public Task DecodeAsync_ProgressiveJpegThatEndsWithinABlock_ReservesForWholeBlocksAsync()
    {
        var original = EmptyJpeg(0xC2, 20, 10, "22 11 11", [1, 2, 3]);

        return ShouldReserveUntilDisposedAsync(original, original.Length + (20 * 10 * 5) + (2 * 6 * 128));
    }

    [Fact]
    public Task DecodeAsync_TiffWithAProgressiveCmykJpeg_ReservesForItsCoefficientsTooAsync()
    {
        var original = JpegStrips(64, 16, 8, 5, 4, EmptyJpeg(0xC2, 64, 8, "11 11 11 11", [1, 2, 3, 4]));

        return ShouldReserveUntilDisposedAsync(original, (original.Length * 2) + (64 * 8 * 4) + (64 * 16 * 13) + (64 * 8 * 4 * 2));
    }

    [Fact]
    public Task DecodeAsync_PngWhoseTextIsCut_ReservesForTheFileAndItsBareCopyAsync()
    {
        var original = PngWith(false, PngParts.Text("Comment", new string('A', 5000)));
        const int textChunk = 4 + 4 + 8 + 5000 + 4;

        return ShouldReserveUntilDisposedAsync(original, original.Length + (original.Length - textChunk) + (12 * 8 * 12));
    }

    [Fact]
    public Task DecodeAsync_AvifCroppedToAFewPixels_ReservesForItsCodedSizeAsync()
    {
        var original = EmbeddedFixtures.Read("avif-clap-irot90-imir1.avif");

        return ShouldReserveUntilDisposedAsync(original, original.Length + (12 * 34 * 26));
    }

    [Theory]
    [InlineData(8, "8", 8 * 8 * 3)]
    [InlineData(16, "8", 8 * 8 * 3 * 2)]
    [InlineData(16, "2", 8 * 2 * 3 * 2)]
    public Task DecodeAsync_TiffInStrips_ReservesForItsLargestStripTooAsync(int bits, string rowsPerStrip, long stripBytes)
    {
        var original = RgbTiff((uint)bits, rowsPerStrip: rowsPerStrip);

        return ShouldReserveUntilDisposedAsync(original, (original.Length * 2) + stripBytes + (8 * 8 * 13));
    }

    [Fact]
    public Task DecodeAsync_TiffWhoseLastStripHoldsATallerJpeg_ReservesForTheWholeJpegAsync()
    {
        var original = GreyJpegStrips(64, 8, 8, GreyJpeg(64, 800, 1));

        return ShouldReserveUntilDisposedAsync(original, (original.Length * 2) + (64 * 8) + (64 * 800 * 13) + (64 * 800 * 2));
    }

    [Fact]
    public async Task DecodeAsync_TiffWithATileTallerThanThePicture_ReservesForThatTileAsWideAsThePictureAsync()
    {
        using var source = new MagickImage(new MagickColor("#A07050"), 200, 150);
        source.Settings.SetDefine(MagickFormat.Tiff, "endian", "lsb");
        source.Settings.SetDefine(MagickFormat.Tiff, "tile-geometry", "64x512");
        var original = source.ToByteArray(MagickFormat.Tiff);

        await ShouldReserveUntilDisposedAsync(original, (original.Length * 2) + (200 * 512 * 3) + (200 * 512 * 13));
    }

    private static async Task<Task<UprightImage>> DecodeAfterTheMemoryIsReturnedAsync(PictureMemory memory, byte[] original, CancellationTokenSource? giveUp = null)
    {
        var everything = memory.ReserveAsync(Allowance, CancellationToken.None);
        everything.IsCompleted.Should().BeTrue("nothing is reserved yet");
        using var other = await everything;
        var decoding = new MagickImageDecoder(memory).DecodeAsync(original, [], giveUp?.Token ?? CancellationToken.None);
        decoding.IsCompleted.Should().BeFalse("it waits for memory");
        if (giveUp is not null)
            await giveUp.CancelAsync();
        return decoding;
    }

    [Fact]
    public async Task DecodeAsync_DecodeFails_ReturnsTheMemoryAsync()
    {
        var memory = PictureMemories.Of(Allowance);

        var decoding = await DecodeAfterTheMemoryIsReturnedAsync(memory, GreyTiff("two-strips", false)[..^51]);
        await Task.WhenAny(decoding).WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

        decoding.Exception.Should().NotBeNull();
        decoding.Exception.InnerException.Should().BeOfType<UnreadableImageException>();
        await memory.ShouldHaveFreeAsync(Allowance);
    }

    [Fact]
    public async Task DecodeAsync_CancelledWhileItWaitsForMemory_TakesNoneAsync()
    {
        using var giveUp = new CancellationTokenSource();
        var memory = PictureMemories.Of(Allowance);

        var decoding = await DecodeAfterTheMemoryIsReturnedAsync(memory, EmbeddedFixtures.Read("exif-image.png"), giveUp);
        await Task.WhenAny(decoding).WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

        decoding.IsCanceled.Should().BeTrue();
        await memory.ShouldHaveFreeAsync(Allowance);
    }

    private static void ShouldBeClose(IMagickColor<byte> colour, int red, int green, int blue)
    {
        colour.R.Should().BeCloseTo((byte)red, 6);
        colour.G.Should().BeCloseTo((byte)green, 6);
        colour.B.Should().BeCloseTo((byte)blue, 6);
    }
}
