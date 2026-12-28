using Anichron.Worker.Ingestion.Proxy;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class ImageCompletenessTests
{
    private const string HeifEndsEarly = "The image data is incomplete: a HEIF box ends after the file or the box that holds it.";
    private const string JpegEndsEarly = "The image data is incomplete: the file ends before the JPEG's end-of-image marker.";
    private const string WebpEndsEarly = "The image data is incomplete: the file ends before the size its RIFF header gives.";
    private const string PngEndsEarly = "The image data is incomplete: the file ends before the PNG's IEND chunk.";
    private const string GifEndsEarly = "The image data is incomplete: the file ends before the GIF's trailer.";
    private const string BmpEndsEarly = "The image data is incomplete: the file ends before the size its BMP header gives.";
    private const string TiffEndsEarly = "The image data is incomplete: the file ends before a tile of the TIFF does.";

    // ==========================================================================
    // HEIF
    // ==========================================================================

    // ftyp (44 bytes) at 0, meta (4479 bytes) at 44, then mdat at 4523 with a 64-bit size that ends at the file's end.
    private static byte[] IphoneHeic() => EmbeddedFixtures.Read("iphone-4732.heic");

    private static Action CheckHeif(byte[] heif) => () => ImageCompleteness.EnsureHeif(heif);

    [Fact]
    public void EnsureHeif_WholeIphoneHeic_Passes()
        => CheckHeif(IphoneHeic()).Should().NotThrow();

    [Theory]
    [InlineData(4000)]
    [InlineData(4525)]
    [InlineData(4527)]
    [InlineData(4535)]
    [InlineData(1_000_000)]
    [InlineData(2_516_053)]
    public void EnsureHeif_IphoneHeicCutShort_Throws(int length)
        => CheckHeif(IphoneHeic()[..length]).Should().Throw<IncompleteImageException>().WithMessage(HeifEndsEarly);

    [Fact]
    public void EnsureHeif_LastBoxEndsExactlyAtTheEndWithAnEmptyBody_Passes()
        => CheckHeif(Hex("00000008 66726565")).Should().NotThrow();

    [Fact]
    public void EnsureHeif_LastBoxHasA64BitSizeAndAnEmptyBody_Passes()
        => CheckHeif(Hex("00000001 6D646174 0000000000000010")).Should().NotThrow();

    [Fact]
    public void EnsureHeif_LastBoxSizedZero_RunsToTheEndAndPasses()
        => CheckHeif(Hex("00000000 6D646174 0102030405")).Should().NotThrow();

    [Fact]
    public void EnsureHeif_BoxOneBytePastTheEnd_Throws()
        => CheckHeif(Hex("00000009 66726565")).Should().Throw<IncompleteImageException>();

    [Theory]
    [InlineData("00000008 66726565 00000000")]
    [InlineData("00000008 66726565 00000000 000000")]
    public void EnsureHeif_ZeroPaddingTooShortForABox_Passes(string hex)
        => CheckHeif(Hex(hex)).Should().NotThrow();

    [Fact]
    public void EnsureHeif_BoxSmallerThanItsHeader_IsUnreadable()
        => CheckHeif(Hex("00000008 66726565 00000007 667265 00000008 66726565"))
            .Should().Throw<UnreadableImageException>().WithMessage(SmallerThanItsHeader);

    // ==========================================================================
    // JPEG
    // ==========================================================================

    private static byte[] BurstJpeg() => EmbeddedFixtures.Read("burst-4386.jpg");

    private static Action CheckJpeg(byte[] jpeg) => () => ImageCompleteness.EnsureJpeg(jpeg);

    [Fact]
    public void EnsureJpeg_WholeIphoneJpeg_Passes()
        => CheckJpeg(BurstJpeg()).Should().NotThrow();

    [Fact]
    public void EnsureJpeg_IphoneJpegCutToHalf_Throws()
    {
        var jpeg = BurstJpeg();

        CheckJpeg(jpeg[..(jpeg.Length / 2)]).Should().Throw<IncompleteImageException>().WithMessage(JpegEndsEarly);
    }

    [Fact]
    public void EnsureJpeg_IphoneJpegWithoutItsLastByte_Throws()
        => CheckJpeg(BurstJpeg()[..^1]).Should().Throw<IncompleteImageException>();

    [Fact]
    public void EnsureJpeg_BytesAfterTheEndOfImage_Pass()
        => CheckJpeg([.. BurstJpeg(), .. Hex("FFD8 FFE1 0010 4D504600")]).Should().NotThrow();

    private const string EmptyScan = "FFDA 0003 00 ";

    private static byte[] JpegOf(string frames, int scans)
        => [.. Hex("FFD8 " + frames), .. Enumerable.Repeat(Hex(EmptyScan), scans).SelectMany(scan => scan), .. Hex("FFD9")];

    // 25000x10000, the whole pixel budget, and 16000x15000.
    private const string LargestFrame = "FFC2 000B 08 2710 61A8 01 011100 ";
    private const string LargeFrame = "FFC2 000B 08 3A98 3E80 01 011100 ";

    [Theory]
    [InlineData(LargestFrame, 20)]
    [InlineData(LargeFrame, 20)]
    [InlineData("FFC2 000B 08 0BB8 0FA0 01 011100 ", 416)]
    [InlineData("FFC2 000B 08 0001 0001 01 011100 ", 1000)]
    [InlineData("FFC4 000B 08 FFFF FFFF 01 011100 ", 21)]
    [InlineData("FFC8 000B 08 FFFF FFFF 01 011100 ", 21)]
    [InlineData("FFCC 000B 08 FFFF FFFF 01 011100 ", 21)]
    [InlineData("FFDB 000B 08 FFFF FFFF 01 011100 ", 21)]
    [InlineData("FFE0 000B 08 FFFF FFFF 01 011100 ", 21)]
    [InlineData("FFD0 ", 21)]
    [InlineData("FFC2 0006 08 FFFF FF ", 21)]
    public void EnsureJpeg_AsManyScansAsThePictureMayHave_Passes(string frames, int scans)
        => CheckJpeg(JpegOf(frames, scans)).Should().NotThrow();

    [Theory]
    [InlineData(LargestFrame, 21, 250_000_000)]
    [InlineData(LargeFrame, 21, 240_000_000)]
    [InlineData("FFC2 000B 08 0BB8 0FA0 01 011100 ", 417, 12_000_000)]
    [InlineData("FFC0 000B 08 2710 61A8 01 011100 ", 21, 250_000_000)]
    [InlineData("FFCF 000B 08 2710 61A8 01 011100 ", 21, 250_000_000)]
    [InlineData(LargestFrame + "FFC2 000B 08 0001 0001 01 011100 ", 21, 250_000_000)]
    [InlineData("FFC2 000B 08 0001 0001 01 011100 " + LargestFrame, 21, 250_000_000)]
    public void EnsureJpeg_MoreScansThanItsPixelsAllow_IsUnreadable(string frames, int scans, long pixels)
        => CheckJpeg(JpegOf(frames, scans)).Should().Throw<UnreadableImageException>()
            .WithMessage($"The JPEG has {scans} scans of {pixels} pixels, more than the 5000000000 the Worker decodes.");

    [Fact]
    public void EnsureJpeg_ScansAfterTheEndOfImage_AreNotCounted()
        => CheckJpeg([.. JpegOf(LargestFrame, 20), .. Hex(EmptyScan)]).Should().NotThrow();

    // An APP1 segment that holds a whole thumbnail, its own end-of-image marker included.
    private static byte[] WithThumbnail(byte[] jpeg)
    {
        var thumbnail = EmbeddedFixtures.Read("exif-camera.jpg");
        var length = thumbnail.Length + 2;
        return [.. jpeg[..2], 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. thumbnail, .. jpeg[2..]];
    }

    [Fact]
    public void EnsureJpeg_WholeJpegWithAThumbnail_Passes()
        => CheckJpeg(WithThumbnail(BurstJpeg())).Should().NotThrow();

    [Fact]
    public void EnsureJpeg_CutJpegWithAWholeThumbnail_Throws()
    {
        var jpeg = WithThumbnail(BurstJpeg());

        CheckJpeg(jpeg[..(jpeg.Length / 2)]).Should().Throw<IncompleteImageException>();
    }

    [Theory]
    [InlineData("FFDA 0003 00 1122 FF00 33 FFD9")]
    [InlineData("FFDA 0003 00 1122 FF01 33 FFD9")]
    [InlineData("FFDA 0003 00 1122 FFD0 33 FFD9")]
    [InlineData("FFDA 0003 00 1122 FFD7 33 FFD9")]
    [InlineData("FFDA 0003 00 1122 FFFFFF D9")]
    [InlineData("FFDA 0003 00 11 FFC4 0003 00 FFDA 0003 00 22 FFD9")]
    [InlineData("00 FFD9")]
    public void EnsureJpeg_MarkersWithinAndBetweenScans_ReachTheEndOfImage(string afterStartOfImage)
        => CheckJpeg(Hex("FFD8 " + afterStartOfImage)).Should().NotThrow();

    [Theory]
    [InlineData("")]
    [InlineData("0000")]
    [InlineData("00D9")]
    [InlineData("FFFF")]
    [InlineData("FFE0")]
    [InlineData("FFE0 00")]
    [InlineData("FFE0 0010 00")]
    [InlineData("FFE0 0002")]
    [InlineData("FFDA 0003 00 1122 FF00 33")]
    [InlineData("FFDA 0003 00 11 FFC4 0003 00 FFDA 0003 00 22")]
    public void EnsureJpeg_DataThatEndsBeforeTheEndOfImage_Throws(string afterStartOfImage)
        => CheckJpeg(Hex("FFD8 " + afterStartOfImage)).Should().Throw<IncompleteImageException>().WithMessage(JpegEndsEarly);

    // ==========================================================================
    // WebP
    // ==========================================================================

    // RIFF size 76, so the whole file is 84 bytes.
    private static byte[] ExifWebp() => EmbeddedFixtures.Read("exif-image.webp");

    private static Action CheckWebp(byte[] webp) => () => ImageCompleteness.EnsureWebp(webp);

    [Fact]
    public void EnsureWebp_WholeWebp_Passes()
        => CheckWebp(ExifWebp()).Should().NotThrow();

    [Theory]
    [InlineData(12)]
    [InlineData(42)]
    [InlineData(83)]
    public void EnsureWebp_WebpCutShort_Throws(int length)
        => CheckWebp(ExifWebp()[..length]).Should().Throw<IncompleteImageException>().WithMessage(WebpEndsEarly);

    [Fact]
    public void EnsureWebp_RiffSizeOneBytePastTheEnd_Throws()
        => CheckWebp([.. Hex("52494646 4D000000"), .. ExifWebp()[8..]])
            .Should().Throw<IncompleteImageException>().WithMessage(WebpEndsEarly);

    [Fact]
    public void EnsureWebp_BytesAfterTheRiffSize_Pass()
        => CheckWebp([.. ExifWebp(), .. Hex("00 52494646")]).Should().NotThrow();

    [Fact]
    public void EnsureWebp_RiffSizeAtTheTopOfItsRange_Throws()
        => CheckWebp([.. Hex("52494646 FFFFFFFF"), .. ExifWebp()[8..]]).Should().Throw<IncompleteImageException>();

    // ==========================================================================
    // PNG
    // ==========================================================================

    // IHDR at 8, IDAT at 33, IEND at 107: 119 bytes.
    private static byte[] ExifPng() => EmbeddedFixtures.Read("exif-image.png");

    private static Action CheckPng(byte[] png) => () => ImageCompleteness.EnsurePng(png);

    private const string Signature = "89504E47 0D0A1A0A ";

    [Fact]
    public void EnsurePng_WholePng_Passes()
        => CheckPng(ExifPng()).Should().NotThrow();

    [Theory]
    [InlineData(8)]
    [InlineData(10)]
    [InlineData(59)]
    [InlineData(107)]
    [InlineData(118)]
    public void EnsurePng_PngCutShort_Throws(int length)
        => CheckPng(ExifPng()[..length]).Should().Throw<IncompleteImageException>().WithMessage(PngEndsEarly);

    [Fact]
    public void EnsurePng_BytesAfterTheIendChunk_Pass()
        => CheckPng([.. ExifPng(), .. Hex("00 49454E44")]).Should().NotThrow();

    [Fact]
    public void EnsurePng_IendChunkThatIsTheOnlyChunk_Passes()
        => CheckPng(Hex(Signature + "00000000 49454E44 AE426082")).Should().NotThrow();

    [Fact]
    public void EnsurePng_IendChunkWithoutItsCrc_Throws()
        => CheckPng(Hex(Signature + "00000000 49454E44 AE4260")).Should().Throw<IncompleteImageException>();

    [Fact]
    public void EnsurePng_IendNamedInsideAChunksData_DoesNotEndThePng()
        => CheckPng(Hex(Signature + "00000004 74455874 49454E44 00000000"))
            .Should().Throw<IncompleteImageException>();

    [Fact]
    public void EnsurePng_ChunkLengthAtTheTopOfItsRange_Throws()
        => CheckPng(Hex(Signature + "FFFFFFFF 49444154 00")).Should().Throw<IncompleteImageException>();

    // ==========================================================================
    // GIF
    // ==========================================================================

    private static byte[] ExifGif() => EmbeddedFixtures.Read("exif-image.gif");

    private static Action CheckGif(byte[] gif) => () => ImageCompleteness.EnsureGif(gif);

    [Fact]
    public void EnsureGif_WholeGif_Passes()
        => CheckGif(ExifGif()).Should().NotThrow();

    [Theory]
    [InlineData(6)]
    [InlineData(473)]
    [InlineData(945)]
    public void EnsureGif_GifCutShort_Throws(int length)
        => CheckGif(ExifGif()[..length]).Should().Throw<IncompleteImageException>().WithMessage(GifEndsEarly);

    [Theory]
    [InlineData("00")]
    [InlineData("0000 21 2C 474946")]
    public void EnsureGif_BytesAfterTheTrailer_Pass(string hex)
        => CheckGif([.. ExifGif(), .. Hex(hex)]).Should().NotThrow();

    private const string ScreenWithoutColours = "474946383961 0100 0100 00 00 00 ";
    private const string ScreenOfTwoColours = "474946383961 0100 0100 80 00 00 3B3B3B 3B3B3B ";
    private const string ScreenOfFourColours = "474946383961 0100 0100 81 00 00 3B3B3B 3B3B3B 3B3B3B 3B3B3B ";
    private const string Image = "2C 0000 0000 0100 0100 00 02 02 3B3B 01 3B 00 ";
    private const string ImageOfTwoColours = "2C 0000 0000 0100 0100 80 3B3B3B 3B3B3B 02 01 3B 00 ";
    private const string Comment = "21 FE 02 3B3B 01 3B 00 ";

    [Theory]
    [InlineData(ScreenWithoutColours)]
    [InlineData(ScreenOfTwoColours)]
    [InlineData(ScreenOfFourColours)]
    [InlineData(ScreenWithoutColours + Image)]
    [InlineData(ScreenWithoutColours + ImageOfTwoColours)]
    [InlineData(ScreenWithoutColours + Comment)]
    [InlineData(ScreenWithoutColours + "21 3B 00 ")]
    [InlineData(ScreenWithoutColours + "00 ")]
    [InlineData(ScreenOfFourColours + Comment + ImageOfTwoColours + "00 " + Image)]
    public void EnsureGif_TrailerByteInsideABlock_IsNotTheTrailer(string blocks)
    {
        CheckGif(Hex(blocks)).Should().Throw<IncompleteImageException>().WithMessage(GifEndsEarly);
        CheckGif(Hex(blocks + "3B")).Should().NotThrow();
        CheckGif(Hex(blocks + "3B 00")).Should().NotThrow();
    }

    [Theory]
    [InlineData("474946383961 0100 0100 80")]
    [InlineData(ScreenWithoutColours + "21")]
    [InlineData(ScreenWithoutColours + "21 FE")]
    [InlineData(ScreenWithoutColours + "21 FE 04 3B3B")]
    [InlineData(ScreenWithoutColours + "2C 0000 0000 0100 0100")]
    [InlineData(ScreenWithoutColours + "2C 0000 0000 0100 0100 00")]
    [InlineData(ScreenWithoutColours + "2C 0000 0000 0100 0100 80 3B3B")]
    [InlineData(ScreenWithoutColours + "2C 0000 0000 0100 0100 00 02 01")]
    public void EnsureGif_BlockCutShort_Throws(string hex)
        => CheckGif(Hex(hex)).Should().Throw<IncompleteImageException>().WithMessage(GifEndsEarly);

    // ==========================================================================
    // BMP
    // ==========================================================================

    // bfSize 2214, the whole file.
    private static byte[] ExifBmp() => EmbeddedFixtures.Read("exif-image.bmp");

    private static Action CheckBmp(byte[] bmp) => () => ImageCompleteness.EnsureBmp(bmp);

    [Fact]
    public void EnsureBmp_WholeBmp_Passes()
        => CheckBmp(ExifBmp()).Should().NotThrow();

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(1107)]
    [InlineData(2213)]
    public void EnsureBmp_BmpCutShort_Throws(int length)
        => CheckBmp(ExifBmp()[..length]).Should().Throw<IncompleteImageException>().WithMessage(BmpEndsEarly);

    [Fact]
    public void EnsureBmp_BytesAfterTheGivenSize_Pass()
        => CheckBmp([.. ExifBmp(), 0x00]).Should().NotThrow();

    [Fact]
    public void EnsureBmp_SizeAtTheTopOfItsRange_Throws()
        => CheckBmp([.. Hex("424D FFFFFFFF"), .. ExifBmp()[6..]]).Should().Throw<IncompleteImageException>();

    // ==========================================================================
    // TIFF
    // ==========================================================================

    private static Action CheckTiff(byte[] tiff) => () => ImageCompleteness.EnsureTiff(tiff);

    [Fact]
    public void EnsureTiff_WholeTiles_Pass()
        => CheckTiff(TiffFiles.Tiled()).Should().NotThrow();

    [Fact]
    public void EnsureTiff_BytesAfterTheTiles_Pass()
        => CheckTiff([.. TiffFiles.Tiled(), 0x00]).Should().NotThrow();

    [Fact]
    public void EnsureTiff_TileWithoutItsLastByte_Throws()
        => CheckTiff(TiffFiles.Tiled()[..^1]).Should().Throw<IncompleteImageException>().WithMessage(TiffEndsEarly);
}
