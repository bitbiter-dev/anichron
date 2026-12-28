using Anichron.Worker.Ingestion.Proxy;
using System.Text;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class XmpPacketTests
{
    private const string Rdf = "<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#' xmlns:a='urn:a' xmlns:b='urn:b'>";

    private static string? Property(string xmp) => XmpPacket.Property(Encoding.UTF8.GetBytes(xmp), "urn:a", "Date");

    [Theory]
    [InlineData("<rdf:Description a:Date='x'/>", "x")]
    [InlineData("<rdf:Description><a:Date>x</a:Date></rdf:Description>", "x")]
    [InlineData("<rdf:Description/><rdf:Description a:Date='x'/>", "x")]
    [InlineData("<rdf:Description a:Other='y'><a:Other>y</a:Other><a:Date>x</a:Date></rdf:Description>", "x")]
    [InlineData("<rdf:Description a:Date='x'><a:Date>y</a:Date></rdf:Description>", "x")]
    [InlineData("<rdf:Description a:Date=''/>", "")]
    [InlineData("<rdf:Description b:Date='x' Date='x'><b:Date>x</b:Date></rdf:Description>", null)]
    [InlineData("<rdf:Description><a:Other a:Date='x'><a:Date>x</a:Date></a:Other></rdf:Description>", null)]
    [InlineData("<a:Date>x</a:Date>", null)]
    [InlineData("<rdf:Description><a:Date>x<a:Other/></a:Date></rdf:Description>", null)]
    [InlineData("<rdf:Description>", null)]
    public void Property_IsTheAttributeOrElementOfADescription(string descriptions, string? expected)
        => Property(Rdf + descriptions + "</rdf:RDF>").Should().Be(expected);

    [Theory]
    [InlineData("\0\0")]
    [InlineData("\u0001\u00FF\u00FE")]
    [InlineData("<?xpacket end='w'?>")]
    public void Property_WhateverFollowsThePacket_IsRead(string after)
        => Property(Rdf + "<rdf:Description a:Date='x'/></rdf:RDF>" + after).Should().Be("x");

    [Fact]
    public void Element_PropertyThatIsAnAttribute_IsMissing()
        => XmpPacket.Element(Encoding.UTF8.GetBytes(Rdf + "<rdf:Description a:Date='x'/></rdf:RDF>"), "urn:a", "Date").Should().BeNull();
}
