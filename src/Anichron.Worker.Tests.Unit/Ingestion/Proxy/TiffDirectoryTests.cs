using Anichron.Worker.Ingestion.Proxy;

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

    [Fact]
    public void TilePixels_LargestTile_DoesNotOverflow()
        => TiffDirectory.TilePixels(Bytes("49492A0008000000 0200 4201040001000000FFFFFFFF 4301040001000000FFFFFFFF"))
            .Should().Be(18446744065119617025);

    [Fact]
    public void TilePixels_SizeOfATypeTheFormatDoesNotAllow_CountsAsTheLargest()
        => TiffDirectory.TilePixels(Bytes("49492A0008000000 0200 420110000100000005000000 430103000100000001000000"))
            .Should().Be(4294967295);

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
}
