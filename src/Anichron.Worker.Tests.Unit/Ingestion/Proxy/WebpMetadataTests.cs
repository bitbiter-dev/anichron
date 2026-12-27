using Anichron.Worker.Ingestion.Proxy;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class WebpMetadataTests
{
    private const string Canvas = "56503858 0A000000 3C000000 070000 070000 ";
    private const string CanvasWithoutMetadata = "56503858 0A000000 30000000 070000 070000 ";
    private const string Profile = "49434350 03000000 A1A2A3 00 ";
    private const string Alpha = "414C5048 02000000 A1A2 ";
    private const string Lossy = "56503820 04000000 B1B2B3B4 ";
    private const string Lossless = "5650384C 03000000 C1C2C3 00 ";
    private const string Unknown = "58585858 03000000 D1D2D3 00 ";
    private const string NulXmp = "584D5000 02000000 3C78 ";

    private static byte[] Riff(params byte[][] chunks)
    {
        byte[] body = [.. chunks.SelectMany(chunk => chunk)];
        return [.. "RIFF"u8, .. BitConverter.GetBytes(body.Length + 4), .. "WEBP"u8, .. body];
    }

    private static byte[] Chunk(string name, byte[] body)
        => [.. Encoding.ASCII.GetBytes(name), .. BitConverter.GetBytes(body.Length), .. body, .. new byte[body.Length % 2]];

    private static byte[] Exif(byte orientation) => Chunk("EXIF", PngParts.ExifOrientation(orientation)[6..]);

    private static byte[] Xmp(int orientation) => Chunk("XMP ", Encoding.ASCII.GetBytes(PngParts.Xmp(orientation)));

    [Theory]
    [InlineData(Canvas + Profile + Alpha + Lossy)]
    [InlineData(Canvas + Lossless)]
    [InlineData(Lossy)]
    [InlineData("")]
    public void Strip_OnlyThePicture_IsTheFileItself(string chunks)
    {
        var webp = Riff(Hex(chunks));

        WebpMetadata.Strip(webp).Should().Be(new BarePicture(webp));
    }

    [Fact]
    public void Strip_EveryOtherChunk_IsDroppedAndNoLongerAnnounced()
        => WebpMetadata.Strip(Riff(Hex(Canvas + Unknown + Profile + NulXmp + Alpha + Lossy), Xmp(1), Hex(Unknown))).File
            .Should().Equal(Riff(Hex(CanvasWithoutMetadata + Profile + Alpha + Lossy)));

    [Fact]
    public void Strip_MetadataBesideASimplePicture_ChangesNothingOfIt()
        => WebpMetadata.Strip(Riff(Exif(6), Hex(Lossy), Hex(Unknown))).File.Should().Equal(Riff(Hex(Lossy)));

    [Fact]
    public void Strip_AnimatedPicture_KeepsItsFirstFrameWithoutMetadata()
    {
        const string animated = "56503858 0A000000 02000000 070000 070000 414E494D 06000000 FFFFFFFF0000 ";
        const string frame = "414E4D46 1C000000 000000 000000 070000 070000 640000 00 " + Lossy;

        WebpMetadata.Strip(Riff(Hex(animated + frame + frame), Exif(6)))
            .Should().BeEquivalentTo(new BarePicture(Riff(Hex(animated + frame)), 6));
    }

    [Fact]
    public void Strip_BytesAfterTheRiffSize_AreNoMetadata()
    {
        byte[] webp = [.. Riff(Hex(Lossy)), .. Exif(6)];

        WebpMetadata.Strip(webp).Should().Be(new BarePicture(webp));
    }

    [Fact]
    public void Strip_ExifAndXmp_GivesTheOrientationOfTheFirstExif()
        => WebpMetadata.Strip(Riff(Hex(Lossy), Xmp(8), Exif(6), Exif(3))).Orientation.Should().Be(6);

    [Fact]
    public void Strip_OnlyXmp_GivesTheOrientationOfTheFirst()
        => WebpMetadata.Strip(Riff(Hex(Lossy), Xmp(8), Xmp(3))).Orientation.Should().Be(8);
}
