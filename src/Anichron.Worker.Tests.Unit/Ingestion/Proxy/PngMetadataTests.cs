using Anichron.Worker.Ingestion.Proxy;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.Proxy.PngParts;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class PngMetadataTests
{
    private const string Icc = "Raw profile type icc";
    private const string Property = "exif:Orientation";

    private static byte[] Header => Chunk("IHDR", 0, 0, 0, 8);
    private static byte[] Pixels => Chunk("IDAT", 1, 2, 3);
    private static byte[] End => Chunk("IEND");

    private static byte[] Png(params byte[][] chunks)
        => [0x89, .. "PNG"u8, 0x0D, 0x0A, 0x1A, 0x0A, .. chunks.SelectMany(chunk => chunk)];

    private static string LongText(int length) => new('A', length);

    private static uint? OrientationOf(params byte[][] chunks) => PngMetadata.Strip(Png([Header, .. chunks, Pixels, End])).Orientation;

    [Theory]
    [InlineData("PLTE")]
    [InlineData("CgBI")]
    [InlineData("tRNS")]
    [InlineData("bKGD")]
    [InlineData("pHYs")]
    [InlineData("orNT")]
    [InlineData("gAMA")]
    [InlineData("cHRM")]
    [InlineData("sRGB")]
    [InlineData("iCCP")]
    [InlineData("cICP")]
    [InlineData("sBIT")]
    public void Strip_ChunkOfThePicture_IsTheFileItself(string type)
    {
        var png = Png(Header, Chunk(type, 1), Pixels, End);

        PngMetadata.Strip(png).Should().Be(new BarePicture(png));
    }

    [Theory]
    [InlineData("tEXt")]
    [InlineData("zTXt")]
    [InlineData("iTXt")]
    [InlineData("eXIf")]
    [InlineData("tIME")]
    [InlineData("sPLT")]
    [InlineData("abCd")]
    public void Strip_AnyOtherChunk_IsDroppedWhereverItIs(string type)
        => PngMetadata.Strip(Png(Chunk(type), Header, Chunk(type, "A\0B"u8.ToArray()), Pixels, Chunk(type, "A"u8.ToArray()), End))
            .Should().BeEquivalentTo(new BarePicture(Png(Header, Pixels, End)));

    [Fact]
    public void Strip_BytesAfterTheEndChunk_AreDropped()
        => PngMetadata.Strip(Png(Header, Pixels, End, Text(Property, "6")))
            .Should().BeEquivalentTo(new BarePicture(Png(Header, Pixels, End)));

    [Theory]
    [InlineData("Raw profile type icc")]
    [InlineData("Raw profile type icm")]
    [InlineData("Raw profile type ICC")]
    public void Strip_ColourProfilesInText_KeepsTheLastOfItsKind(string keyword)
        => PngMetadata.Strip(Png(Header, Text(keyword, "a"), Text(keyword, "b"), Pixels, CompressedText(keyword, "c"), End)).File
            .Should().Equal(Png(Header, Pixels, CompressedText(keyword, "c"), End));

    [Fact]
    public void Strip_ManyProfilesOfDifferentNames_KeepsNone()
        => PngMetadata.Strip(Png(Header, [.. Enumerable.Range(0, 5000).SelectMany(i => Text($"Raw profile type p{i}", "\nx\n 1\n00\n"))], Pixels, End)).File
            .Should().Equal(Png(Header, Pixels, End));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Strip_ColourProfileOfTheWholeLimit_IsKept(bool compressed)
    {
        var text = LongText(PngMetadata.TextLimit);
        var png = Png(Header, compressed ? CompressedText(Icc, text) : Text(Icc, text), Pixels, End);

        PngMetadata.Strip(png).File.Should().BeSameAs(png);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Strip_ColourProfileOverTheLimit_IsDropped(bool compressed)
    {
        var text = LongText(PngMetadata.TextLimit + 1);

        PngMetadata.Strip(Png(Header, compressed ? CompressedText(Icc, text) : Text(Icc, text), Pixels, End)).File
            .Should().Equal(Png(Header, Pixels, End));
    }

    [Theory]
    [InlineData("zTXt", "\0\0\u0001\u0002\u0003\u0004")]
    [InlineData("zTXt", "\0\u0001")]
    [InlineData("zTXt", "\0")]
    [InlineData("iTXt", "\0\u0001\0\0\0A")]
    public void Strip_ColourProfileInATextMagickDoesNotRead_IsDropped(string type, string afterKeyword)
        => PngMetadata.Strip(Png(Header, Chunk(type, Encoding.Latin1.GetBytes(Icc + afterKeyword)), Pixels, End)).File
            .Should().Equal(Png(Header, Pixels, End));

    [Theory]
    [InlineData("exif:Orientation")]
    [InlineData("EXIF:orientation")]
    [InlineData("tiff:Orientation")]
    public void Strip_OrientationInAnyKindOfText_IsGiven(string keyword)
    {
        OrientationOf(Text(keyword, "6")).Should().Be(6);
        OrientationOf(CompressedText(keyword, "6")).Should().Be(6);
        OrientationOf(InternationalText(keyword, "6")).Should().Be(6);
        OrientationOf(Chunk("iTXt", Encoding.Latin1.GetBytes($"{keyword}\0\0\0de\0Lage\06"))).Should().Be(6);
    }

    [Theory]
    [InlineData("iTXt", "exif:Orientation\0\u0001\0\0\06")]
    [InlineData("iTXt", "exif:Orientation\0")]
    [InlineData("iTXt", "exif:Orientation\0\0")]
    [InlineData("zTXt", "exif:Orientation\0\u0001")]
    [InlineData("tEXt", "exif:Orientation")]
    [InlineData("tEXt", "exif:Orientations\06")]
    [InlineData("tEXt", "Orientation\06")]
    public void Strip_OrientationInATextMagickDoesNotRead_IsNotGiven(string type, string body)
        => OrientationOf(Chunk(type, Encoding.Latin1.GetBytes(body))).Should().BeNull();

    [Fact]
    public void Strip_OrientationInACompressedInternationalText_IsNotGiven()
        => OrientationOf(CompressedInternationalText(Property, "6")).Should().BeNull();

    [Fact]
    public void Strip_TextCompressedWithAPresetDictionary_IsNotRead()
        => OrientationOf(Chunk("zTXt", [.. "exif:Orientation\0\0"u8, .. Convert.FromHexString("78BB1C1304ADCB473015CC0025E30503")])).Should().BeNull();

    [Fact]
    public void Strip_SeveralTextsOfOneKeyword_GivesTheLastOnesOrientation()
        => OrientationOf(Text(Property, "3"), Text(Property, "8"), Text(Property, "6")).Should().Be(6);

    [Theory]
    [InlineData(PngMetadata.TextLimit, 6u)]
    [InlineData(PngMetadata.TextLimit + 1, null)]
    public void Strip_OrientationInALongText_IsGivenWithinTheLimit(int length, uint? expected)
    {
        var text = "6".PadRight(length);

        OrientationOf(Text(Property, text)).Should().Be(expected);
        OrientationOf(CompressedText(Property, text)).Should().Be(expected);
        OrientationOf(InternationalText(Property, text)).Should().Be(expected);
    }

    private static byte[] Raw(string type, byte[] profile) => Text($"Raw profile type {type}", RawProfile(type, profile));

    public static TheoryData<string> Sources() => ["property", "exif", "app1", "chunk", "8bim", "xmp", "raw-xmp", "tiff"];

    private static byte[] Source(string kind, byte orientation) => kind switch
    {
        "property" => Text("exif:Orientation", $"{orientation}"),
        "chunk" => Chunk("eXIf", ExifOrientation(orientation)[6..]),
        "exif" => Raw("exif", ExifOrientation(orientation)),
        "app1" => Raw("app1", ExifOrientation(orientation)),
        "8bim" => Raw("8bim", Photoshop(1058, ExifOrientation(orientation))),
        "tiff" => Text("tiff:Orientation", $"{orientation}"),
        "xmp" => InternationalText("XML:com.adobe.xmp", Xmp(orientation)),
        "raw-xmp" => Raw("xmp", Encoding.ASCII.GetBytes(Xmp(orientation))),
        _ => throw new InvalidOperationException($"Not a kind: {kind}."),
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public void Strip_OrientationInSeveralPlaces_GivesTheOneOfTheFirstKind(string kind)
    {
        var later = Sources().Select(row => row.Data).SkipWhile(other => other != kind).Skip(1);

        OrientationOf([.. later.Select(other => Source(other, 3)), Source(kind, 6)]).Should().Be(6);
    }

    [Theory]
    [InlineData("\nexif\n")]
    [InlineData("exif\n")]
    [InlineData("\n\nexif\n")]
    public void Strip_RawProfileOfManyShortLines_IsRead(string type)
        => OrientationOf(Text("Raw profile type exif", type + "26\n" + string.Concat(Convert.ToHexString(ExifOrientation(6)).Select(digit => $"{digit}\n")))).Should().Be(6);

    [Fact]
    public void Strip_ColourProfileInAPhotoshopText_GivesIt()
        => PngMetadata.Strip(Png(Header, Raw("8bim", Photoshop(1039, [1, 2])), Pixels, End))
            .Should().BeEquivalentTo(new BarePicture(Png(Header, Pixels, End), null, [1, 2]));

    [Fact]
    public void Strip_RawProfileWithBrokenHex_IsReadUpToIt()
        => OrientationOf(Text("Raw profile type exif", RawProfile("exif", ExifOrientation(6)).TrimEnd() + "zz")).Should().Be(6);
}
