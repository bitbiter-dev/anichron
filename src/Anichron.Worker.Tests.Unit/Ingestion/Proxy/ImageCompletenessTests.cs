using Anichron.Worker.Ingestion.Proxy;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;
using static Anichron.Worker.Tests.Unit.Ingestion.Proxy.TiffFiles;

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
        => CheckTiff(Tiled()).Should().NotThrow();

    [Fact]
    public void EnsureTiff_BytesAfterTheTiles_Pass()
        => CheckTiff([.. Tiled(), 0x00]).Should().NotThrow();

    [Fact]
    public void EnsureTiff_TileWithoutItsLastByte_Throws()
        => CheckTiff(Tiled()[..^1]).Should().Throw<IncompleteImageException>().WithMessage(TiffEndsEarly);

    // ==========================================================================
    // The JPEGs in a TIFF
    // ==========================================================================

    private const uint Jpeg = 7;
    private const uint OldStyleJpeg = 6;

    // 25000x1000, a tenth of the pixel budget: ten of them with 20 scans each go through all the pixels a file may take.
    private const string TenthFrame = "FFC2 000B 08 03E8 61A8 01 011100 ";

    private static byte[] JpegStrips(byte[] data, uint[] starts, params uint[] counts)
        => WithData(false, data, start =>
        [
            new(Compression, Short, Jpeg),
            new(StripOffsets, Long, [.. starts.Select(at => start + at)]),
            new(StripByteCounts, Long, counts),
        ]);

    private static uint[] Times(int times, uint value) => [.. Enumerable.Repeat(value, times)];

    private static byte[] SharedStrips(byte[] jpeg, int strips) => JpegStrips(jpeg, Times(strips, 0), Times(strips, (uint)jpeg.Length));

    private static void ShouldGoThroughTooMuch(byte[] tiff, long work)
        => CheckTiff(tiff).Should().Throw<UnreadableImageException>()
            .WithMessage($"Decoding the TIFF goes through {work} pixels or bytes, more than the 5000000000 the Worker decodes.");

    [Fact]
    public void EnsureTiff_JpegStripsWithAsManyScansAsAJpegMayHave_Passes()
        => CheckTiff(SharedStrips(JpegOf(TenthFrame, 20), 10)).Should().NotThrow();

    [Fact]
    public void EnsureTiff_OneJpegStripMore_IsUnreadable()
        => ShouldGoThroughTooMuch(SharedStrips(JpegOf(TenthFrame, 20), 11), 5_500_000_000);

    [Theory]
    [InlineData(false, Long, StripOffsets, StripByteCounts)]
    [InlineData(true, Long, StripOffsets, StripByteCounts)]
    [InlineData(false, Long, TileOffsets, TileByteCounts)]
    [InlineData(true, Long, TileOffsets, TileByteCounts)]
    [InlineData(false, Short, StripOffsets, StripByteCounts)]
    [InlineData(false, SignedShort, StripOffsets, StripByteCounts)]
    [InlineData(true, SignedLong, StripOffsets, StripByteCounts)]
    [InlineData(false, DirectoryOffset, StripOffsets, StripByteCounts)]
    [InlineData(false, Long8, StripOffsets, StripByteCounts)]
    [InlineData(true, SignedLong8, StripOffsets, StripByteCounts)]
    [InlineData(false, DirectoryOffset8, TileOffsets, TileByteCounts)]
    [InlineData(false, Long, TileOffsets, StripByteCounts)]
    public void EnsureTiff_JpegStripsOrTilesWithTooManyScans_AreUnreadable(bool bigEndian, ushort type, ushort offsets, ushort counts)
    {
        var jpeg = JpegOf(TenthFrame, 21);

        ShouldGoThroughTooMuch(WithData(bigEndian, jpeg, start =>
        [
            new(Compression, Short, Jpeg),
            new(offsets, type, Times(10, start)),
            new(counts, type, Times(10, (uint)jpeg.Length)),
        ]), 5_250_000_000);
    }

    [Fact]
    public void EnsureTiff_DifferentJpegStrips_AreAddedUp()
    {
        var first = JpegOf(LargestFrame, 19);
        var second = JpegOf(TenthFrame, 11);

        ShouldGoThroughTooMuch(JpegStrips([.. first, .. second], [0, (uint)first.Length], (uint)first.Length, (uint)second.Length), 5_025_000_000);
    }

    [Fact]
    public void EnsureTiff_JpegStripWithoutItsEndOfImage_IsCounted()
        => ShouldGoThroughTooMuch(SharedStrips(JpegOf(LargestFrame, 21)[..^2], 1), 5_250_000_000);

    [Fact]
    public void EnsureTiff_ScansAfterAStripsByteCount_AreNotCounted()
    {
        var jpeg = JpegOf(LargestFrame, 21);

        CheckTiff(JpegStrips(jpeg, [0], (uint)(jpeg.Length - 7))).Should().NotThrow();
    }

    [Theory]
    [InlineData(new uint[] { 0 })]
    [InlineData(new uint[] { })]
    [InlineData(new uint[] { uint.MaxValue })]
    public void EnsureTiff_JpegStripWithoutAUsableByteCount_IsReadToTheEndOfTheFile(uint[] counts)
        => ShouldGoThroughTooMuch(JpegStrips(JpegOf(LargestFrame, 21), [0], counts), 5_250_000_000);

    [Theory]
    [InlineData("FFD7")]
    [InlineData("00D8")]
    [InlineData("FF")]
    public void EnsureTiff_StripThatStartsWithoutAStartOfImage_IsNoJpeg(string start)
        => CheckTiff(SharedStrips([.. Hex(start), .. JpegOf(LargestFrame, 21)[2..]], 1)).Should().NotThrow();

    [Theory]
    [InlineData(Long, uint.MaxValue)]
    [InlineData(Ascii, 1)]
    public void EnsureTiff_JpegStripOutsideTheFile_Passes(ushort type, uint offset)
        => CheckTiff(Tiff(false, new(Compression, Short, Jpeg), new(StripOffsets, type, offset), new(StripByteCounts, Long, 100))).Should().NotThrow();

    [Fact]
    public void EnsureTiff_JpegStripWhoseOffsetTakes64Bits_IsNotReadAtItsLowerHalf()
    {
        var jpeg = JpegOf(LargestFrame, 21);
        var tiff = WithData(false, jpeg, start =>
            [new(Compression, Short, Jpeg), new(StripOffsets, Long8, start), new(StripByteCounts, Long, (uint)jpeg.Length)]);
        tiff[^(jpeg.Length + 1)] = 1;

        CheckTiff(tiff).Should().NotThrow();
    }

    private static byte[] CompressedAs(params Entry[] compression)
    {
        var jpeg = JpegOf(LargestFrame, 21);
        return WithData(false, jpeg, start => [.. compression, new(StripOffsets, Long, start), new(StripByteCounts, Long, (uint)jpeg.Length)]);
    }

    [Theory]
    [InlineData(Short, new uint[] { 7 })]
    [InlineData(Short, new uint[] { 7, 7, 7 })]
    [InlineData(OneByte, new uint[] { 7 })]
    [InlineData(SignedByte, new uint[] { 7 })]
    [InlineData(SignedLong, new uint[] { 7 })]
    public void EnsureTiff_CompressionThatSaysJpeg_IsCounted(ushort type, uint[] compression)
        => ShouldGoThroughTooMuch(CompressedAs(new Entry(Compression, type, compression)), 5_250_000_000);

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(8)]
    public void EnsureTiff_OtherCompression_IsNotReadAsJpegs(uint compression)
        => CheckTiff(CompressedAs(new Entry(Compression, Short, compression))).Should().NotThrow();

    [Fact]
    public void EnsureTiff_NoCompression_IsNotReadAsJpegs()
        => CheckTiff(CompressedAs()).Should().NotThrow();

    [Fact]
    public void EnsureTiff_CompressionGivenTwice_TakesTheFirst()
    {
        ShouldGoThroughTooMuch(CompressedAs(new(Compression, Short, Jpeg), new(Compression, Short, 1)), 5_250_000_000);
        CheckTiff(CompressedAs(new(Compression, Short, 1), new(Compression, Short, Jpeg))).Should().NotThrow();
    }

    [Theory]
    [InlineData(StripOffsets, TileOffsets)]
    [InlineData(TileOffsets, StripOffsets)]
    public void EnsureTiff_OffsetsUnderBothTags_TakesTheLater(ushort earlier, ushort later)
    {
        var jpeg = JpegOf(LargestFrame, 21);
        byte[] With(uint first, uint second) => WithData(false, jpeg, start =>
        [
            new(Compression, Short, Jpeg), new(earlier, Long, start + first), new(StripByteCounts, Long, (uint)jpeg.Length),
            new(later, Long, start + second), new(Photometric, Short, 1),
        ]);

        ShouldGoThroughTooMuch(With(1, 0), 5_250_000_000);
        CheckTiff(With(0, 1)).Should().NotThrow();
    }

    // Frames of 1x1 with the sampling given, whose blocks are 8 pixels per sampling step.
    [Theory]
    [InlineData("01 011100", 64)]
    [InlineData("01 012100", 128)]
    [InlineData("01 011200", 128)]
    [InlineData("03 012200 021100 031100", 256)]
    [InlineData("03 011100 021100 034200", 512)]
    [InlineData("01 010000", 64)]
    public void EnsureTiff_JpegSmallerThanItsBlocks_CountsWholeBlocks(string components, int pixels)
    {
        var frame = Hex("08 0001 0001 " + components);
        var jpeg = JpegOf($"FFC2 {frame.Length + 2:X4} {Convert.ToHexString(frame)}", 100);
        var most = (int)(5_000_000_000 / (100L * pixels));

        CheckTiff(SharedStrips(jpeg, most)).Should().NotThrow();
        ShouldGoThroughTooMuch(SharedStrips(jpeg, most + 1), (most + 1) * 100L * pixels);
    }

    [Theory]
    [InlineData("0009 FFF8", 1_048_448)]
    [InlineData("FFF8 0009", 1_048_448)]
    [InlineData("0010 FFF8", 1_048_448)]
    public void EnsureJpeg_FrameThatEndsInsideABlock_CountsTheWholeBlock(string sides, int pixels)
    {
        var frame = $"FFC2 000B 08 {sides} 01 011100 ";
        var most = 5_000_000_000 / pixels;

        CheckJpeg(JpegOf(frame, (int)most)).Should().NotThrow();
        CheckJpeg(JpegOf(frame, (int)most + 1)).Should().Throw<UnreadableImageException>();
    }

    [Fact]
    public void EnsureJpeg_FrameHeaderCutInsideAComponent_CountsItsPixels()
        => CheckJpeg(JpegOf("FFC2 0009 08 2710 61A8 01 01 ", 21)).Should().Throw<UnreadableImageException>()
            .WithMessage("The JPEG has 21 scans of 250000000 pixels, more than the 5000000000 the Worker decodes.");

    [Fact]
    public void EnsureTiff_SharedJpegLongerThanItsScansArePixels_CountsItsBytes()
    {
        var jpeg = JpegOf(string.Concat(Enumerable.Repeat("FFFE 0002 ", 250_000)) + "FFC2 000B 08 0008 0008 01 011100 ", 1);
        var most = (int)(5_000_000_000 / jpeg.Length);

        CheckTiff(SharedStrips(jpeg, most)).Should().NotThrow();
        ShouldGoThroughTooMuch(SharedStrips(jpeg, most + 1), (most + 1L) * jpeg.Length);
    }

    [Fact]
    public void EnsureTiff_JpegStripsOfSeparatePlanes_AreAllCounted()
    {
        var jpeg = JpegOf(LargestFrame, 7);

        ShouldGoThroughTooMuch(WithData(false, jpeg, start =>
        [
            new(Width, Long, 25000), new(Length, Long, 10000), new(Compression, Short, Jpeg), new(StripOffsets, Long, Times(3, start)),
            new(Samples, Short, 3), new(StripByteCounts, Long, Times(3, (uint)jpeg.Length)), new(PlanarConfiguration, Short, 2),
        ]), 5_250_000_000);
    }

    // Two strips from the same byte on, which has no end-of-image marker, so each is read to its end.
    private static byte[] OverlappingStrips(int secondCount)
    {
        var jpeg = JpegOf(TenthFrame, 40)[..^2];
        return JpegStrips(jpeg, [0, 0], (uint)jpeg.Length, (uint)secondCount);
    }

    private static readonly int bytesBeforeTheStrips = OverlappingStrips(0).Length - (JpegOf(TenthFrame, 40).Length - 2);

    [Fact]
    public void EnsureTiff_OverlappingJpegStripsNoLongerThanTheFile_Passes()
    {
        CheckTiff(OverlappingStrips(bytesBeforeTheStrips)).Should().NotThrow();
    }

    [Fact]
    public void EnsureTiff_OverlappingJpegStripsLongerThanTheFile_AreUnreadable()
    {
        CheckTiff(OverlappingStrips(bytesBeforeTheStrips + 1)).Should().Throw<UnreadableImageException>()
            .WithMessage("The JPEGs in the TIFF overlap: together they are longer than the file.");
    }

    [Fact]
    public void EnsureTiff_JpegStripsWhoseByteCountsReachIntoTheNext_Pass()
    {
        var jpeg = JpegOf("FFC2 000B 08 0008 0008 01 011100 ", 30);

        CheckTiff(JpegStrips([.. Enumerable.Repeat(jpeg, 30).SelectMany(bytes => bytes)], [.. Enumerable.Range(0, 30).Select(n => (uint)(n * jpeg.Length))], Times(30, uint.MaxValue)))
            .Should().NotThrow();
    }

    private static byte[] OldStyle(uint width, uint length, params Entry[] entries)
        => Tiff(false, [new(Width, Long, width), new(Length, Long, length), new(Compression, Short, OldStyleJpeg), .. entries]);

    private static readonly Entry[] fivePlanes = [new(Samples, Short, 5), new(PlanarConfiguration, Short, 2)];

    [Fact]
    public void EnsureTiff_OldStyleJpegWithPlanes_CountsEachStripAgainForEveryLaterOne()
    {
        CheckTiff(OldStyle(10000, 40000, [.. fivePlanes, new(RowsPerStrip, Long, 10000)])).Should().NotThrow();
        ShouldGoThroughTooMuch(OldStyle(10001, 40000, [.. fivePlanes, new(RowsPerStrip, Long, 10000)]), 5_000_500_000);
        ShouldGoThroughTooMuch(OldStyle(10000, 40001, [.. fivePlanes, new(RowsPerStrip, Long, 10000)]), 7_500_000_000);
    }

    [Fact]
    public void EnsureTiff_OldStyleJpegWithPlanesInTiles_CountsEachTileAgainForEveryLaterOne()
    {
        Entry[] tiles = [.. fivePlanes, new(TileWidth, Long, 10000), new(TileLength, Long, 10000)];

        CheckTiff(OldStyle(20000, 20000, tiles)).Should().NotThrow();
        ShouldGoThroughTooMuch(OldStyle(20001, 20000, tiles), 10_500_000_000);
        ShouldGoThroughTooMuch(OldStyle(20000, 20001, tiles), 10_500_000_000);
    }

    [Theory]
    [InlineData(new uint[] { })]
    [InlineData(new uint[] { 50000 })]
    [InlineData(new uint[] { uint.MaxValue })]
    public void EnsureTiff_OldStyleJpegWithPlanesOfOneStrip_CountsEachPlaneOnce(uint[] rowsPerStrip)
    {
        Entry[] entries = [.. fivePlanes, .. rowsPerStrip.Select(rows => new Entry(RowsPerStrip, Long, rows))];

        CheckTiff(OldStyle(25000, 40000, entries)).Should().NotThrow();
        ShouldGoThroughTooMuch(OldStyle(25001, 40000, entries), 5_000_200_000);
    }

    [Fact]
    public void EnsureTiff_OldStyleJpegWithoutASampleCount_HasThreePlanes()
        => ShouldGoThroughTooMuch(OldStyle(50000, 50000, new Entry(PlanarConfiguration, Short, 2)), 7_500_000_000);

    [Theory]
    [InlineData(1, 2)]
    [InlineData(5, 1)]
    public void EnsureTiff_OldStyleJpegWithoutPlanes_IsDecodedOnce(uint samples, uint planarConfiguration)
        => CheckTiff(OldStyle(25000, 10000, new(Samples, Short, samples), new(PlanarConfiguration, Short, planarConfiguration), new(RowsPerStrip, Short, 8)))
            .Should().NotThrow();

    [Theory]
    [InlineData(1, 1, false)]
    [InlineData(2, 1, true)]
    [InlineData(1, 2, true)]
    [InlineData(0, 1, true)]
    public void EnsureTiff_OldStyleJpegThatListsOneStrip_HasNoPlanesWhateverItSays(int offsets, int counts, bool hasPlanes)
    {
        var tiff = OldStyle(4000, 3000, [.. fivePlanes, new(RowsPerStrip, Short, 8), new(StripOffsets, Long, Times(offsets, 8)), new(StripByteCounts, Long, Times(counts, 8))]);

        if (hasPlanes)
            ShouldGoThroughTooMuch(tiff, 11_280_000_000);
        else
            CheckTiff(tiff).Should().NotThrow();
    }

    [Fact]
    public void EnsureTiff_OldStyleJpegWithoutAPlanarConfiguration_IsDecodedOnce()
        => CheckTiff(OldStyle(25000, 10000, new(Samples, Short, 5), new(RowsPerStrip, Short, 8))).Should().NotThrow();

    [Fact]
    public void EnsureTiff_OldStyleJpegWithPlanesButNoSize_Passes()
        => CheckTiff(Tiff(false, [new(Compression, Short, OldStyleJpeg), .. fivePlanes])).Should().NotThrow();

    // ==========================================================================
    // The bytes of a TIFF's strips and tiles
    // ==========================================================================

    private const int BlockLength = 100_000;
    private const int MostBlocks = 50_000;

    private static byte[] SharedBlocks(int blocks, uint count, params Entry[] entries)
        => WithData(false, new byte[BlockLength], start =>
            [.. entries, new(StripOffsets, Long, Times(blocks, start)), new(StripByteCounts, Long, Times(blocks, count))]);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(32773)]
    [InlineData(32946)]
    [InlineData(34925)]
    [InlineData(50000)]
    [InlineData(50001)]
    public void EnsureTiff_StripsThatShareTheirBytes_CountThemEachTime(uint compression)
    {
        var entry = new Entry(Compression, Short, compression);

        CheckTiff(SharedBlocks(MostBlocks, BlockLength, entry)).Should().NotThrow();
        ShouldGoThroughTooMuch(SharedBlocks(MostBlocks + 1, BlockLength, entry), 5_000_100_000);
    }

    [Fact]
    public void EnsureTiff_SharedStripsWithoutACompression_CountTheirBytes()
        => ShouldGoThroughTooMuch(SharedBlocks(MostBlocks + 1, BlockLength), 5_000_100_000);

    [Fact]
    public void EnsureTiff_TilesThatShareTheirBytes_CountThemEachTime()
        => ShouldGoThroughTooMuch(WithData(true, new byte[BlockLength], start =>
        [
            new(Compression, Short, 8), new(TileWidth, Short, 16), new(TileLength, Short, 16),
            new(TileOffsets, Long, Times(MostBlocks + 1, start)), new(TileByteCounts, Long, Times(MostBlocks + 1, BlockLength)),
        ]), 5_000_100_000);

    [Fact]
    public void EnsureTiff_StripsWhoseByteCountsReachPastTheFile_CountWhatTheFileHolds()
    {
        var entry = new Entry(Compression, Short, 8);

        CheckTiff(SharedBlocks(MostBlocks, uint.MaxValue, entry)).Should().NotThrow();
        ShouldGoThroughTooMuch(SharedBlocks(MostBlocks + 1, uint.MaxValue, entry), 5_000_100_000);
    }

    [Fact]
    public void EnsureTiff_StripsWithAByteCountOfZero_CountOnlyInAnOldStyleJpeg()
    {
        CheckTiff(SharedBlocks(MostBlocks + 1, 0, new Entry(Compression, Short, 8))).Should().NotThrow();
        ShouldGoThroughTooMuch(SharedBlocks(MostBlocks + 1, 0, new Entry(Compression, Short, OldStyleJpeg)), 5_000_100_000);
    }

    [Fact]
    public void ScanBudget_IsMoreThanTheStripsOfAnyFileThatShareNothing()
        => ImageCompleteness.ScanBudget.Should().BeGreaterThan((ulong)Array.MaxLength);

    // Five planes of 1000 strips, whose shared bytes count in the strip at the given place of each plane.
    private static byte[] OldStylePlanes(int place)
    {
        const int strips = 1000;
        const int length = 1_000_000;
        uint[] counts = [.. Enumerable.Range(0, 5 * strips).Select(strip => strip % strips == place ? length : 1u)];
        return WithData(false, new byte[length], start =>
        [
            new(Width, Short, 8), new(Length, Short, 8 * strips), new(Compression, Short, OldStyleJpeg), .. fivePlanes, new(RowsPerStrip, Short, 8),
            new(StripOffsets, Long, Times(5 * strips, start)), new(StripByteCounts, Long, counts),
        ]);
    }

    // The other strips count 1 byte each: 5 * (999 + ... + 1) = 2,497,500.
    [Fact]
    public void EnsureTiff_OldStyleJpegWithPlanes_CountsAStripsBytesAgainForEveryLaterOne()
    {
        ShouldGoThroughTooMuch(OldStylePlanes(0), 5_002_497_500);
        CheckTiff(OldStylePlanes(1)).Should().NotThrow();
        CheckTiff(OldStylePlanes(999)).Should().NotThrow();
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(5, 1)]
    public void EnsureTiff_OldStyleJpegWithoutPlanes_CountsItsBytesOnce(uint samples, uint planarConfiguration)
    {
        Entry[] entries =
        [
            new(Width, Short, 8), new(Length, Short, 8000), new(Compression, Short, OldStyleJpeg), new(Samples, Short, samples),
            new(PlanarConfiguration, Short, planarConfiguration), new(RowsPerStrip, Short, 8),
        ];

        CheckTiff(SharedBlocks(MostBlocks, BlockLength, entries)).Should().NotThrow();
        ShouldGoThroughTooMuch(SharedBlocks(MostBlocks + 1, BlockLength, entries), 5_000_100_000);
    }

    [Fact]
    public void EnsureTiff_OldStyleJpegWithPlanesButNoSize_CountsItsBytesOnce()
    {
        Entry[] entries = [new(Compression, Short, OldStyleJpeg), .. fivePlanes];

        CheckTiff(SharedBlocks(MostBlocks, BlockLength, entries)).Should().NotThrow();
        ShouldGoThroughTooMuch(SharedBlocks(MostBlocks + 1, BlockLength, entries), 5_000_100_000);
    }

    // Five planes of 1000 strips, so the stream is gone through 5000 times. It starts the given bytes before the end of the file.
    private static byte[] OldStyleStream(int length, uint[] lengths, uint planarConfiguration = 2)
        => WithData(false, new byte[length], start =>
        [
            new(Width, Short, 8), new(Length, Short, 8000), new(Compression, Short, OldStyleJpeg), new(Samples, Short, 5),
            new(PlanarConfiguration, Short, planarConfiguration), new(RowsPerStrip, Short, 8), new(JpegStream, Long, start),
            .. lengths.Select(given => new Entry(JpegStreamLength, Long, given)),
        ]);

    [Theory]
    [InlineData(new uint[] { 1_000_001 })]
    [InlineData(new uint[] { 0 })]
    [InlineData(new uint[] { })]
    [InlineData(new uint[] { uint.MaxValue })]
    public void EnsureTiff_OldStyleJpegWithPlanesAndAStream_CountsTheStreamForEveryStrip(uint[] lengths)
        => ShouldGoThroughTooMuch(OldStyleStream(1_000_001, lengths), 5_000_005_000);

    [Fact]
    public void EnsureTiff_OldStyleJpegWithPlanesAndAStreamWithinTheBound_Passes()
        => CheckTiff(OldStyleStream(1_000_001, [1_000_000])).Should().NotThrow();

    [Fact]
    public void EnsureTiff_OldStyleJpegWithoutPlanes_CountsItsStreamOnce()
    {
        var entry = new Entry(Compression, Short, OldStyleJpeg);

        CheckTiff(OldStyleStream(1_000_001, [1_000_001], planarConfiguration: 1)).Should().NotThrow();
        ShouldGoThroughTooMuch(SharedBlocks(MostBlocks, BlockLength, entry, new(JpegStream, Long, 8), new(JpegStreamLength, Long, 1000)), 5_000_001_000);
    }

    [Fact]
    public void EnsureTiff_OldStyleJpegWhoseStreamStartsAtZero_HasNone()
        => CheckTiff(SharedBlocks(MostBlocks, BlockLength, new(Compression, Short, OldStyleJpeg), new(JpegStream, Long, 0), new(JpegStreamLength, Long, 1000)))
            .Should().NotThrow();

    // ==========================================================================
    // What comes out of a TIFF's tiles
    // ==========================================================================

    // A picture 16 pixels wide in tiles of 62,500x16, a million pixels each.
    private static byte[] WideTiles(uint length, params Entry[] entries)
        => Tiff(false, [new(Width, Short, 16), new(Length, Long, length), new(TileWidth, Long, 62_500), new(TileLength, Short, 16), .. entries]);

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(Jpeg)]
    [InlineData(8)]
    [InlineData(32773)]
    [InlineData(34925)]
    [InlineData(50000)]
    public void EnsureTiff_TilesWiderThanThePicture_CountWholeWhateverTheCompression(uint compression)
    {
        var entry = new Entry(Compression, Short, compression);

        CheckTiff(WideTiles(4_999 * 16, entry)).Should().NotThrow();
        CheckTiff(WideTiles(5_000 * 16, entry)).Should().NotThrow();
        ShouldGoThroughTooMuch(WideTiles((5_000 * 16) + 1, entry), 5_001_000_000);
    }

    [Fact]
    public void EnsureTiff_TilesOfAnOldStyleJpegWithoutASampleCount_CountThreeSamples()
    {
        var entry = new Entry(Compression, Short, OldStyleJpeg);

        CheckTiff(WideTiles(1_666 * 16, entry)).Should().NotThrow();
        ShouldGoThroughTooMuch(WideTiles((1_666 * 16) + 1, entry), 5_001_000_000);
        CheckTiff(WideTiles(5_000 * 16, entry, new(Samples, Short, 1))).Should().NotThrow();
    }

    [Fact]
    public void EnsureTiff_TilesTallerThanThePicture_CountWhole()
    {
        static byte[] Tall(uint width) => Tiff(false, new(Width, Long, width), new(Length, Short, 16), new(TileWidth, Short, 16), new(TileLength, Long, 62_500));

        CheckTiff(Tall(5_000 * 16)).Should().NotThrow();
        ShouldGoThroughTooMuch(Tall((5_000 * 16) + 1), 5_001_000_000);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void EnsureTiff_TilesOfSeveralSamples_CountEachSampleInOnePlaneOrSeveral(uint planarConfiguration)
    {
        Entry[] entries = [new(Compression, Short, 8), new(Samples, Short, 5), new(PlanarConfiguration, Short, planarConfiguration)];

        CheckTiff(WideTiles(1_000 * 16, entries)).Should().NotThrow();
        ShouldGoThroughTooMuch(WideTiles((1_000 * 16) + 1, entries), 5_005_000_000);
    }

    [Theory]
    [InlineData(1, 5_000, 5_001_000_000)]
    [InlineData(8, 5_000, 5_001_000_000)]
    [InlineData(16, 2_500, 5_002_000_000)]
    [InlineData(32, 1_250, 5_004_000_000)]
    public void EnsureTiff_TilesOfAnySampleSize_CountWholeBytes(uint bits, uint tiles, long work)
    {
        var entry = new Entry(Bits, Short, bits);

        CheckTiff(WideTiles(tiles * 16, entry)).Should().NotThrow();
        ShouldGoThroughTooMuch(WideTiles((tiles * 16) + 1, entry), work);
    }

    // 15,800x15,800 pixels in 62 tiles each way.
    [Theory]
    [InlineData(1, 16)]
    [InlineData(4, 8)]
    [InlineData(4, 16)]
    [InlineData(5, 16)]
    [InlineData(4, 32)]
    public void EnsureTiff_OrdinaryTilesOfTheWholePixelBudget_Pass(uint samples, uint bits)
        => CheckTiff(Tiff(false,
            new(Width, Short, 15_800), new(Length, Short, 15_800), new(Bits, Short, Times((int)samples, bits)), new(Compression, Short, 8),
            new(Samples, Short, samples), new(TileWidth, Short, 256), new(TileLength, Short, 256))).Should().NotThrow();

    [Fact]
    public void EnsureTiff_StripsOfAPictureOverTheBound_AreLeftToThePixelBudget()
        => CheckTiff(Tiff(false, new(Width, Long, 100_000), new(Length, Long, 100_000), new(RowsPerStrip, Short, 1))).Should().NotThrow();
}
