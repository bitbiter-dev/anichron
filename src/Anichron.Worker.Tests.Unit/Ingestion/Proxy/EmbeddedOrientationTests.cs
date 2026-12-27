using Anichron.Worker.Ingestion.Proxy;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;
using static Anichron.Worker.Tests.Unit.Ingestion.Proxy.PngParts;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class EmbeddedOrientationTests
{
    private const string Rdf = "xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'";
    private const string Tiff = "xmlns:tiff='http://ns.adobe.com/tiff/1.0/'";

    [Theory]
    [InlineData("49492A00 08000000 0100 1201 0300 01000000 06000000 00000000", 6u)]
    [InlineData("4D4D002A 00000008 0001 0112 0003 00000001 00080000 00000000", 8u)]
    [InlineData("457869660000 49492A00 08000000 0100 1201 0300 01000000 06000000 00000000", 6u)]
    [InlineData("49492A00 08000000 0200 0F01 0200 01000000 41000000 1201 0300 01000000 03000000 00000000", 3u)]
    [InlineData("49492A00 08000000 0100 0F01 0200 01000000 41000000 00000000", null)]
    [InlineData("49492B00 08000000 0100 1201 0300 01000000 06000000 00000000", null)]
    [InlineData("49492A00", null)]
    [InlineData("", null)]
    public void OfExif_IsTheOneOfTheFirstDirectory(string hex, uint? expected)
        => EmbeddedOrientation.OfExif(Hex(hex)).Should().Be(expected);

    [Theory]
    [InlineData("<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF " + Rdf + "><rdf:Description " + Tiff + "><tiff:Make>a</tiff:Make><tiff:Orientation> 6 </tiff:Orientation></rdf:Description></rdf:RDF></x:xmpmeta>", 6u)]
    [InlineData("<?xpacket begin='' id='W5M0MpCehiHzreSzNTczkc9d'?><x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF " + Rdf + "><rdf:Description " + Tiff + "><tiff:Orientation>8</tiff:Orientation></rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end='w'?>", 8u)]
    [InlineData("<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF " + Rdf + "><rdf:Description " + Tiff + "><tiff:Orientation>left</tiff:Orientation></rdf:Description></rdf:RDF></x:xmpmeta>", null)]
    [InlineData("<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF " + Rdf + "><rdf:Description xmlns:tiff='urn:other'><tiff:Orientation>6</tiff:Orientation></rdf:Description></rdf:RDF></x:xmpmeta>", null)]
    [InlineData("<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF " + Rdf + "><rdf:Description " + Tiff + "><tiff:Thumbnail><tiff:Orientation>6</tiff:Orientation></tiff:Thumbnail></rdf:Description></rdf:RDF></x:xmpmeta>", null)]
    [InlineData("<x:xmpmeta xmlns:x='adobe:ns:meta/'/>", null)]
    [InlineData("<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF", null)]
    [InlineData("<!DOCTYPE a [<!ENTITY b '6'>]><x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF " + Rdf + "><rdf:Description " + Tiff + "><tiff:Orientation>6</tiff:Orientation></rdf:Description></rdf:RDF></x:xmpmeta>", null)]
    [InlineData("", null)]
    public void OfXmp_IsTheElementOfTheDescription(string xmp, uint? expected)
        => EmbeddedOrientation.OfXmp(Encoding.UTF8.GetBytes(xmp)).Should().Be(expected);

    [Fact]
    public void OfPhotoshop_ExifAndXmp_IsTheOneOfTheExif()
        => EmbeddedOrientation.OfPhotoshop([
            .. Photoshop(1058, ExifOrientation(6)), .. Photoshop(1060, Even(Xmp(8)))]).Should().Be(6);

    [Fact]
    public void OfPhotoshop_OnlyXmp_IsTheOneOfTheXmp()
        => EmbeddedOrientation.OfPhotoshop([
            .. Photoshop(1039, ExifOrientation(3)), .. Photoshop(1060, Even(Xmp(8)))]).Should().Be(8);

    [Theory]
    [InlineData("3842494D 040F 00 00 00000001 41 00")]
    [InlineData("3842494D 040F 02 4142 00 00000002 4142")]
    [InlineData("3842494D 040F 03 414243 00000000")]
    public void OfPhotoshop_ResourceAfterAPaddedOne_IsFound(string before)
        => EmbeddedOrientation.OfPhotoshop([.. Hex(before), .. Photoshop(1058, ExifOrientation(6))]).Should().Be(6);

    [Theory]
    [InlineData("3842494D 0422 00 00 0000001B")]
    [InlineData("3842494D 0422 00 00 0000")]
    [InlineData("3842494D 0422 FF")]
    [InlineData("3842494D 0422")]
    [InlineData("4D655361 0422 00 00 0000001A")]
    [InlineData("")]
    public void OfPhotoshop_BrokenResource_EndsThem(string header)
        => EmbeddedOrientation.OfPhotoshop([.. Hex(header), .. header.Length > 26 ? ExifOrientation(6)[6..] : []]).Should().BeNull();

    [Fact]
    public void OfPhotoshop_LastResourceWithoutItsPadding_IsRead()
    {
        byte[] odd = [.. ExifOrientation(6), 0];

        EmbeddedOrientation.OfPhotoshop([.. Hex("3842494D 0422 00 00"), .. UInt32((uint)odd.Length), .. odd]).Should().Be(6);
    }

    private static byte[] Even(string text) => Encoding.ASCII.GetBytes(text.Length % 2 == 0 ? text : text + " ");
}
