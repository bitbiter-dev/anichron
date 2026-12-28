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
    [InlineData("<!DOCTYPE a [<!ENTITY b '6'>]><rdf:RDF " + Rdf + "><rdf:Description " + Tiff + "><tiff:Orientation>&b;</tiff:Orientation></rdf:Description></rdf:RDF>", null)]
    [InlineData("<rdf:RDF " + Rdf + "><rdf:Description " + Tiff + "><tiff:Orientation>6</tiff:Orientation></rdf:Description></rdf:RDF>", 6u)]
    [InlineData("<rdf:RDF " + Rdf + "><rdf:Description " + Tiff + "><tiff:Thumbnail><tiff:Orientation>3</tiff:Orientation></tiff:Thumbnail><tiff:Orientation>6</tiff:Orientation></rdf:Description></rdf:RDF>", 6u)]
    [InlineData("<rdf:RDF xmlns:rdf='urn:other'><rdf:Description " + Tiff + "><tiff:Orientation>6</tiff:Orientation></rdf:Description></rdf:RDF>", null)]
    [InlineData("", null)]
    public void OfXmp_IsTheElementOfTheDescription(string xmp, uint? expected)
        => EmbeddedOrientation.OfXmp(Encoding.UTF8.GetBytes(xmp)).Should().Be(expected);

    [Theory]
    [InlineData("")]
    [InlineData("\uFEFF")]
    [InlineData("\n ")]
    [InlineData("<?xml version='1.0' encoding='utf-16'?>")]
    [InlineData("<?xml version='1.0' encoding='none'?>")]
    [InlineData("<!DOCTYPE a [<!ENTITY b 'c'>]>")]
    public void OfXmp_WhateverIsBeforeIt_IsRead(string before)
        => EmbeddedOrientation.OfXmp(Encoding.UTF8.GetBytes(before + Xmp(6))).Should().Be(6);

    [Theory]
    [InlineData("6", 6u)]
    [InlineData(" 6 ", 6u)]
    [InlineData("-1", null)]
    [InlineData("left", null)]
    [InlineData("", null)]
    public void Number_IsTheOneTheTextHolds(string text, uint? expected)
        => EmbeddedOrientation.Number(Encoding.ASCII.GetBytes(text)).Should().Be(expected);
}
