using Anichron.Worker.Ingestion.Proxy;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class TiffTileSizeTests
{
    private static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace(" ", string.Empty, StringComparison.Ordinal));

    [Theory]
    [InlineData("49492A0008000000 0300 000104000100000008000000 420104000100000060EA0000 430103000100000002000000", 120000)]
    [InlineData("4D4D002A00000008 0003 010000040000000100000008 0142000400000001 0000EA60 0143000300000001 00020000", 120000)]
    [InlineData("49492A000A000000 FFFF 0200 420103000100000005000000 430103000100000007000000", 35)]
    [InlineData("49492A0008000000 0400 420103000100000005000000 430103000100000007000000 420103000100000003000000 430103000100000002000000", 35)]
    public void Pixels_TiledPicture_IsTheTilesSize(string hex, ulong pixels)
        => TiffTileSize.Pixels(Bytes(hex)).Should().Be(pixels);

    [Fact]
    public void Pixels_LargestTile_DoesNotOverflow()
        => TiffTileSize.Pixels(Bytes("49492A0008000000 0200 4201040001000000FFFFFFFF 4301040001000000FFFFFFFF"))
            .Should().Be(18446744065119617025);

    [Fact]
    public void Pixels_SizeOfATypeTheFormatDoesNotAllow_CountsAsTheLargest()
        => TiffTileSize.Pixels(Bytes("49492A0008000000 0200 420110000100000005000000 430103000100000001000000"))
            .Should().Be(4294967295);

    [Theory]
    [InlineData("49492A00")]
    [InlineData("49492A00080000")]
    [InlineData("49492A00FFFFFFFF")]
    [InlineData("49492A000800000002")]
    [InlineData("49492A0008000000 0200 420103000100000005000000 4301030001000000070000")]
    [InlineData("49492A0008000000 0100 420103000100000005000000 430103000100000007000000")]
    [InlineData("49492A0008000000 0100 000104000100000008000000")]
    public void Pixels_NoWholeTileSize_IsZero(string hex)
        => TiffTileSize.Pixels(Bytes(hex)).Should().Be(0);
}
