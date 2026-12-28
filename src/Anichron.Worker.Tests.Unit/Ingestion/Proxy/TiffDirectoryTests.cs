using Anichron.Worker.Ingestion.Proxy;
using static Anichron.Worker.Tests.Unit.Ingestion.Proxy.TiffFiles;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class TiffDirectoryTests
{
    private static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace(" ", string.Empty, StringComparison.Ordinal));

    [Theory]
    [InlineData("49492A0008000000 0300 000104000100000008000000 420104000100000060EA0000 430103000100000002000000", 120000)]
    [InlineData("4D4D002A00000008 0003 010000040000000100000008 0142000400000001 0000EA60 0143000300000001 00020000", 120000)]
    [InlineData("49492A000A000000 FFFF 0200 420103000100000005000000 430103000100000007000000", 35)]
    [InlineData("49492A0008000000 0400 420103000100000005000000 430103000100000007000000 420103000100000003000000 430103000100000002000000", 35)]
    public void TilePixels_TiledPicture_IsTheTilesSize(string hex, ulong pixels)
        => TiffDirectory.TilePixels(Bytes(hex)).Should().Be(pixels);

    [Theory]
    [InlineData("49492A00")]
    [InlineData("49492A00080000")]
    [InlineData("49492A00FFFFFFFF")]
    [InlineData("49492A000800000002")]
    [InlineData("49492A0008000000 0200 420103000100000005000000 4301030001000000070000")]
    [InlineData("49492A0008000000 0100 420103000100000005000000 430103000100000007000000")]
    [InlineData("49492A0008000000 0100 000104000100000008000000")]
    public void TilePixels_NoWholeTileSize_IsZero(string hex)
        => TiffDirectory.TilePixels(Bytes(hex)).Should().Be(0);

    [Theory]
    [InlineData("49492A0008000000 0100 150103000100000005000000")]
    [InlineData("4D4D002A00000008 0001 011500030000000100050000")]
    [InlineData("49492A0008000000 0100 150104000100000005000000")]
    [InlineData("49492A0008000000 0100 160103000100000006000000")]
    public void TilePixels_SamplesOfACmykPictureWithAlpha_AreRead(string hex)
        => TiffDirectory.TilePixels(Bytes(hex)).Should().Be(0);

    [Theory]
    [InlineData("49492A0008000000 0100 150103000100000006000000", 6)]
    [InlineData("4D4D002A00000008 0001 011500030000000100060000", 6)]
    [InlineData("49492A0008000000 0300 150103000100000003000000 15010300010000001E000000 150103000100000004000000", 30)]
    [InlineData("49492A0008000000 0100 150110000100000003000000", 4294967295)]
    public void TilePixels_MoreSamplesThanACmykPictureWithAlpha_IsUnreadable(string hex, uint samples)
    {
        var act = () => TiffDirectory.TilePixels(Bytes(hex));

        act.Should().Throw<UnreadableImageException>()
            .WithMessage($"The TIFF has {samples} samples per pixel, more than the 5 the Worker decodes.");
    }

    // ==========================================================================
    // The bytes a tile or strip takes
    // ==========================================================================

    private static void ShouldTake(UInt128 bytes, byte[] tiff)
    {
        var act = () => TiffDirectory.TilePixels(tiff);

        act.Should().Throw<UnreadableImageException>()
            .WithMessage($"A tile or strip of the TIFF takes {bytes} bytes, more than the 1250000000 the Worker decodes.");
    }

    private static void ShouldBeWithinTheBound(byte[] tiff)
        => TiffDirectory.TilePixels(tiff).Should().Be(0);

    private static byte[] LargeStrip(bool bigEndian, params Entry[] entries)
        => Tiff(bigEndian, [new(Width, Long, 50000), new(Length, Long, 50000), .. entries]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TilePixels_StripOfTheWholeByteBudget_IsRead(bool bigEndian)
        => ShouldBeWithinTheBound(Tiff(bigEndian, new(Width, Short, 25000), new(Length, Short, 10000), new(Bits, Short, 8, 8, 8, 8, 8), new(Samples, Short, 5)));

    [Fact]
    public void TilePixels_StripOneRowOverTheByteBudget_IsUnreadable()
        => ShouldTake(1250125000, Tiff(false, new(Width, Short, 25000), new(Length, Short, 10001), new(Bits, Short, 8, 8, 8, 8, 8), new(Samples, Short, 5)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TilePixels_TileWithLargeSamples_IsUnreadable(bool bigEndian)
        => ShouldTake(9995714560, Tiff(bigEndian, new(Width, Short, 8), new(Length, Short, 8),
            new(Bits, Short, 64, 64, 64, 64, 64), new(Samples, Short, 5), new(TileWidth, Short, 15808), new(TileLength, Short, 15808)));

    [Fact]
    public void TilePixels_LargestTile_DoesNotOverflow()
        => ShouldTake(UInt128.Parse("49517601548356780906512384000", System.Globalization.CultureInfo.InvariantCulture),
            Tiff(false, new(Bits, Long, uint.MaxValue), new(Samples, Short, 5), new(TileWidth, Long, uint.MaxValue), new(TileLength, Long, uint.MaxValue)));

    [Theory]
    [InlineData(1, 2500000000)]
    [InlineData(8, 2500000000)]
    [InlineData(9, 5000000000)]
    [InlineData(16, 5000000000)]
    [InlineData(17, 7500000000)]
    [InlineData(64, 20000000000)]
    public void TilePixels_BitsPerSample_AreRoundedUpToBytes(uint bits, long bytes)
        => ShouldTake((UInt128)bytes, LargeStrip(false, new Entry(Bits, Short, bits)));

    [Fact]
    public void TilePixels_NoBitsAndNoSamples_IsOneSampleOfOneByte()
        => ShouldTake(2500000000, LargeStrip(false));

    [Theory]
    [InlineData(false, Short, new uint[] { 8, 16 }, 5000000000)]
    [InlineData(true, Short, new uint[] { 16, 8 }, 5000000000)]
    [InlineData(false, Short, new uint[] { 8, 8, 32 }, 10000000000)]
    [InlineData(true, Short, new uint[] { 8, 8, 32 }, 10000000000)]
    [InlineData(false, Long, new uint[] { 8, 24 }, 7500000000)]
    [InlineData(false, OneByte, new uint[] { 8, 24, 16 }, 7500000000)]
    [InlineData(true, OneByte, new uint[] { 8, 8, 8, 8, 24 }, 7500000000)]
    public void TilePixels_SeveralBitsPerSample_CountTheLargest(bool bigEndian, ushort type, uint[] bits, long bytes)
        => ShouldTake((UInt128)bytes, LargeStrip(bigEndian, new Entry(Bits, type, bits)));

    [Fact]
    public void TilePixels_ValuesOutsideTheFile_CountAsTheLargest()
        => ShouldTake((UInt128)2500000000 * 536870912, LargeStrip(false, new Entry(Bits, Short, 8, 8, 8))[..^2]);

    [Theory]
    [InlineData(50000u)]
    [InlineData(50001u)]
    [InlineData(uint.MaxValue)]
    [InlineData(0u)]
    public void TilePixels_RowsPerStripOfThePictureOrMore_IsTheWholePicture(uint rows)
        => ShouldTake(2500000000, LargeStrip(false, new Entry(RowsPerStrip, Long, rows)));

    [Fact]
    public void TilePixels_BytesOutsideTheFile_CountAsTheLargest()
        => ShouldTake((UInt128)2500000000 * 536870912, LargeStrip(false, new Entry(Bits, OneByte, 8, 8, 8, 8, 8))[..^1]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TilePixels_SizeAndSamplesStoredAsBytes_AreRead(bool bigEndian)
        => ShouldBeWithinTheBound(Tiff(bigEndian, new(Width, OneByte, 8), new(Length, OneByte, 8), new(Bits, OneByte, 8, 8, 8), new(Samples, OneByte, 3)));

    [Fact]
    public void TilePixels_LargePictureInSmallStrips_IsRead()
        => ShouldBeWithinTheBound(LargeStrip(false, new Entry(Bits, Short, 16, 16, 16), new Entry(Samples, Short, 3), new Entry(RowsPerStrip, Short, 16)));

    [Theory]
    [InlineData(Short, new uint[] { 1, 1 })]
    [InlineData(Short, new uint[] { })]
    [InlineData(Ascii, new uint[] { 1 })]
    public void TilePixels_EntryTheDecoderDoesNotTake_CountsAsTheLargest(ushort type, uint[] rows)
        => ShouldTake(2500000000, LargeStrip(false, new Entry(RowsPerStrip, type, rows)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TilePixels_LongTilesOfAWidePicture_TakeTheWidthOfThePicture(bool bigEndian)
        => ShouldTake(2100000000, Tiff(bigEndian, new(Width, Short, 3500), new(Length, Short, 8), new(Bits, Short, 8, 8, 8),
            new(Samples, Short, 3), new(TileWidth, Short, 16), new(TileLength, Long, 200000)));

    [Fact]
    public void TilePixels_SmallTilesOfALargePicture_AreRead()
        => TiffDirectory.TilePixels(LargeStrip(false, new Entry(Bits, Short, 16), new Entry(TileWidth, Short, 256), new Entry(TileLength, Short, 512)))
            .Should().Be(131072);

    [Theory]
    [InlineData(TileWidth)]
    [InlineData(TileLength)]
    public void TilePixels_OnlyOneSideOfATile_IsATiledPicture(ushort side)
        => ShouldBeWithinTheBound(LargeStrip(false, new Entry(side, Short, 256)));

    [Fact]
    public void TilePixels_TileSizeOfATypeTheFormatDoesNotAllow_CountsAsTheLargest()
        => ShouldTake(4294967295, Tiff(false, new(TileWidth, Ascii, 5), new(TileLength, Short, 1)));

    [Fact]
    public void LargestBlock_Strips_IsOneStrip()
        => TiffDirectory.LargestBlock(LargeStrip(false, new Entry(Bits, Short, 16, 16, 16), new Entry(Samples, Short, 3), new Entry(RowsPerStrip, Short, 16)))
            .Should().Be(new HeldBlock(800_000, 4_800_000));

    [Fact]
    public void LargestBlock_Tiles_IsOneTileAsWideAsThePicture()
        => TiffDirectory.LargestBlock(LargeStrip(false, new Entry(Bits, Short, 16), new Entry(TileWidth, Short, 256), new Entry(TileLength, Short, 512)))
            .Should().Be(new HeldBlock(25_600_000, 51_200_000));

    // ==========================================================================
    // Where the tiles end
    // ==========================================================================

    private static readonly Entry[] tileSize = [new(TileWidth, Short, 16), new(TileLength, Short, 16)];

    [Theory]
    [InlineData(false, Short, TileOffsets, TileByteCounts)]
    [InlineData(true, Short, TileOffsets, TileByteCounts)]
    [InlineData(false, Long, TileOffsets, TileByteCounts)]
    [InlineData(true, Long, TileOffsets, TileByteCounts)]
    [InlineData(false, Long8, TileOffsets, TileByteCounts)]
    [InlineData(true, Long8, TileOffsets, TileByteCounts)]
    [InlineData(false, Long, StripOffsets, StripByteCounts)]
    [InlineData(false, Long, TileOffsets, StripByteCounts)]
    public void TilesEnd_TilesUpToTheEndOfTheFile_IsTheFilesLength(bool bigEndian, ushort type, ushort offsets, ushort counts)
    {
        var tiff = Tiled(bigEndian, type, offsets, counts);

        TiffDirectory.TilesEnd(tiff).Should().Be((UInt128)tiff.Length);
    }

    [Theory]
    [InlineData(TileWidth)]
    [InlineData(TileLength)]
    public void TilesEnd_OnlyOneSideOfATile_IsATiledPicture(ushort side)
        => TiffDirectory.TilesEnd(Tiff(false, new(side, Short, 16), new(TileOffsets, Long, 1000), new(TileByteCounts, Long, 30))).Should().Be(1030);

    [Fact]
    public void TilesEnd_PictureInStrips_IsZero()
        => TiffDirectory.TilesEnd(InStrips(false, 256, 256)).Should().Be(0);

    [Fact]
    public void TilesEnd_LastTileStoredFirst_IsTheEndOfTheFurthest()
        => TiffDirectory.TilesEnd(Tiff(false, [.. tileSize, new(TileOffsets, Long, 5000, 9000, 7000), new(TileByteCounts, Long, 10, 20, 3000)])).Should().Be(10000);

    [Fact]
    public void TilesEnd_OneShortTile_IsReadFromTheEntry()
        => TiffDirectory.TilesEnd(Tiff(false, [.. tileSize, new(TileOffsets, Short, 1000), new(TileByteCounts, Short, 30)])).Should().Be(1030);

    [Fact]
    public void TilesEnd_OffsetStoredAsAByte_IsRead()
        => TiffDirectory.TilesEnd(Tiff(false, [.. tileSize, new(TileOffsets, OneByte, 100), new(TileByteCounts, OneByte, 30)])).Should().Be(130);

    [Fact]
    public void TilesEnd_BothTags_TakesTheTiles()
        => TiffDirectory.TilesEnd(Tiff(false,
            [new(StripOffsets, Long, 9000), new(StripByteCounts, Long, 900), .. tileSize, new(TileOffsets, Long, 1000), new(TileByteCounts, Long, 30)])).Should().Be(1030);

    [Theory]
    [InlineData(new uint[] { 10 })]
    [InlineData(new uint[] { })]
    public void TilesEnd_TileWithoutAByteCount_EndsWhereItStarts(uint[] counts)
        => TiffDirectory.TilesEnd(Tiff(false, [.. tileSize, new(TileOffsets, Long, 1000, 2000), new(TileByteCounts, Long, counts)])).Should().Be(2000);

    [Fact]
    public void TilesEnd_OffsetsOfATypeTheFormatDoesNotAllow_IsZero()
        => TiffDirectory.TilesEnd(Tiff(false, [.. tileSize, new(TileOffsets, Ascii, 100), new(TileByteCounts, Long, 30)])).Should().Be(0);

    [Fact]
    public void TilesEnd_LargestOffsetAndByteCount_DoNotOverflow()
        => TiffDirectory.TilesEnd(Tiff(false, [.. tileSize, new(TileOffsets, Long, uint.MaxValue), new(TileByteCounts, Long, uint.MaxValue)])).Should().Be(8589934590);

    // Six tiles are listed, the nth ending at n * 1000.
    private static UInt128 EndOfSixTiles(params Entry[] picture)
        => TiffDirectory.TilesEnd(Tiff(false,
            [.. picture, .. tileSize, new(TileOffsets, Long, 900, 1900, 2900, 3900, 4900, 5900), new(TileByteCounts, Long, 100, 100, 100, 100, 100, 100)]));

    [Theory]
    [InlineData(1, 1, 1000)]
    [InlineData(16, 16, 1000)]
    [InlineData(17, 16, 2000)]
    [InlineData(16, 17, 2000)]
    [InlineData(48, 16, 3000)]
    [InlineData(32, 32, 4000)]
    [InlineData(33, 32, 6000)]
    [InlineData(uint.MaxValue, uint.MaxValue, 6000)]
    public void TilesEnd_MoreTilesListedThanThePictureHas_IgnoresTheSurplus(uint width, uint length, int end)
        => EndOfSixTiles(new(Width, Long, width), new(Length, Long, length)).Should().Be((UInt128)end);

    [Theory]
    [InlineData(1, 1000)]
    [InlineData(2, 3000)]
    public void TilesEnd_PlanarConfiguration_HasTilesPerSampleOnlyWhenSeparate(uint planarConfiguration, int end)
        => EndOfSixTiles(new(Width, Short, 16), new(Length, Short, 16), new(Samples, Short, 3), new(PlanarConfiguration, Short, planarConfiguration))
            .Should().Be((UInt128)end);

    [Fact]
    public void TilesEnd_SeparatePlanesWithoutASampleCount_IsOnePlane()
        => EndOfSixTiles(new(Width, Short, 16), new(Length, Short, 16), new(PlanarConfiguration, Short, 2)).Should().Be(1000);

    [Fact]
    public void TilesEnd_NoOffsets_IsZero()
        => TiffDirectory.TilesEnd(Tiff(false, tileSize)).Should().Be(0);
}
