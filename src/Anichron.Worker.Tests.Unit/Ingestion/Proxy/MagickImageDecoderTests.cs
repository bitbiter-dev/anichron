using Anichron.Worker.Ingestion.Proxy;
using ImageMagick;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class MagickImageDecoderTests
{
    private static Task<UprightImage> DecodeAsync(byte[] original)
        => new MagickImageDecoder().DecodeAsync(original, TestContext.Current.CancellationToken);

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
        var act = () => DecodeAsync(System.Text.Encoding.ASCII.GetBytes(content));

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
        System.Text.Encoding.ASCII.GetBytes(brand).CopyTo(heif.AsSpan(8));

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
        System.Text.Encoding.ASCII.GetBytes(version).CopyTo(gif.AsSpan());

        using var image = await DecodeAsync(gif);

        image.Size.Should().Be(new PixelSize(44, 28));
    }

    [Theory]
    [InlineData("iphone-4732.heic")]
    [InlineData("burst-4386.jpg")]
    [InlineData("exif-image.webp")]
    [InlineData("exif-image.png")]
    [InlineData("exif-image.gif")]
    [InlineData("exif-image.bmp")]
    [InlineData("exif-image.avif")]
    public async Task DecodeAsync_SampleCutToHalf_ThrowsThatItsDataIsIncompleteAsync(string fixture)
    {
        var original = EmbeddedFixtures.Read(fixture);

        var act = () => DecodeAsync(original[..(original.Length / 2)]);

        await act.Should().ThrowAsync<IncompleteImageException>();
    }

    [Theory]
    [InlineData("00000018667479706865696300000000686569636D696631")]
    [InlineData("FFD8FFD9")]
    [InlineData("89504E470D0A1A0A0000000049454E44AE426082")]
    [InlineData("474946383961003B")]
    [InlineData("424D0600000000")]
    [InlineData("49492A0000000000")]
    [InlineData("524946460400000057454250")]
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

    private static byte[] CmykJpeg(bool tagged)
    {
        using var source = new MagickImage(new MagickColor("#A07050"), 8, 8);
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

    private static void ShouldBeClose(IMagickColor<byte> colour, int red, int green, int blue)
    {
        colour.R.Should().BeCloseTo((byte)red, 6);
        colour.G.Should().BeCloseTo((byte)green, 6);
        colour.B.Should().BeCloseTo((byte)blue, 6);
    }
}
