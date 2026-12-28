using Anichron.Worker.Ingestion.Proxy;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;
using static Anichron.Worker.Tests.Unit.Ingestion.Proxy.PngParts;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class EmbeddedMetadataTests
{
    private const ushort Profile = 1039;
    private const ushort Exif = 1058;
    private const ushort Packet = 1060;

    private static byte[] XmpBlock(int orientation) => Photoshop(Packet, Encoding.ASCII.GetBytes(Xmp(orientation).PadRight(400)));

    private static BarePicture Of(params byte[][] blocks) => new EmbeddedMetadata { Photoshop = blocks.SelectMany(block => block).ToArray() }.Of([]);

    [Theory]
    [InlineData(true, true, true, true, 1u)]
    [InlineData(false, true, true, true, 2u)]
    [InlineData(false, false, true, true, 3u)]
    [InlineData(false, false, false, true, 4u)]
    [InlineData(false, false, false, false, null)]
    public void Of_OrientationInSeveralPlaces_GivesExifFirstAndPhotoshopsLast(bool exif, bool photoshopExif, bool xmp, bool photoshopXmp, uint? expected)
    {
        byte[] blocks = [.. photoshopXmp ? XmpBlock(4) : [], .. photoshopExif ? Photoshop(Exif, ExifOrientation(2)) : []];

        new EmbeddedMetadata { Exif = exif ? ExifOrientation(1) : [], Xmp = xmp ? Encoding.ASCII.GetBytes(Xmp(3)) : [], Photoshop = blocks }
            .Of([7]).Should().BeEquivalentTo(new BarePicture([7], expected));
    }

    [Fact]
    public void Of_ColourProfileInAPhotoshopBlock_GivesIt()
        => Of(Photoshop(Profile, [1, 2]), Photoshop(1028, [3, 4])).Should().BeEquivalentTo(new BarePicture([], null, [1, 2]));

    [Fact]
    public void Of_SeveralPhotoshopBlocksOfAKind_GivesTheLast()
        => Of(Photoshop(Profile, [1, 2]), Photoshop(Exif, ExifOrientation(3)), Photoshop(Profile, [3, 4]), Photoshop(Exif, ExifOrientation(6)))
            .Should().BeEquivalentTo(new BarePicture([], 6, [3, 4]));

    [Fact]
    public void Of_LastPhotoshopBlockOfAKindIsEmpty_GivesNone()
        => Of(Photoshop(Exif, ExifOrientation(6)), Photoshop(Exif, [])).Orientation.Should().BeNull();

    [Theory]
    [InlineData("3842494D 040F 00 00 00000001 41 00")]
    [InlineData("3842494D 0404 02 4142 00 00000002 4142")]
    [InlineData("3842494D 0404 03 414243 00000000")]
    public void Of_PhotoshopBlockAfterAPaddedOne_IsFound(string before)
        => Of(Hex(before), Photoshop(Exif, ExifOrientation(6))).Orientation.Should().Be(6);

    [Theory]
    [InlineData("3842494D 040F 00 00 00000003 4142")]
    [InlineData("3842494D 040F 00 00 0000")]
    [InlineData("3842494D 040F FF")]
    [InlineData("3842494D 040F")]
    [InlineData("4D655361 040F 00 00 00000002 4142")]
    [InlineData("")]
    public void Of_BrokenPhotoshopBlock_IsNotRead(string block)
        => Of(Hex(block)).Should().BeEquivalentTo(new BarePicture([]));

    [Fact]
    public void Of_LastPhotoshopBlockWithoutItsPadding_IsRead()
        => Of(Hex("3842494D 040F 00 00 00000003 414243")).ColourProfile.Should().Equal("ABC"u8.ToArray());
}
