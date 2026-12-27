using Anichron.Worker.Ingestion.Proxy;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.Proxy.PngParts;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class PngTextTests
{
    private const string Exif = "Raw profile type exif";
    private const int KeywordAndNul = 22;

    private static byte[] Header => Chunk("IHDR", 0, 0, 0, 8);
    private static byte[] Pixels => Chunk("IDAT", 1, 2, 3);
    private static byte[] End => Chunk("IEND");

    private static byte[] Png(params byte[][] chunks)
        => [0x89, .. "PNG"u8, 0x0D, 0x0A, 0x1A, 0x0A, .. chunks.SelectMany(chunk => chunk)];

    private static string LongText(int length) => new('A', length);

    private static byte[] ExifCosting(int cost) => Text(Exif, LongText(cost - PngText.ChunkCost - KeywordAndNul));

    private static byte[] CompressedExifCosting(int cost)
    {
        var inflated = cost;
        for (var i = 0; i < 5; i++)
            inflated = cost - StoredCost(CompressedText(Exif, LongText(inflated)));
        var chunk = CompressedText(Exif, LongText(inflated));
        (StoredCost(chunk) + inflated).Should().Be(cost);
        return chunk;
    }

    private static int StoredCost(byte[] chunk) => chunk.Length - Framing + PngText.ChunkCost;

    [Theory]
    [InlineData("Raw profile type exif")]
    [InlineData("Raw profile type 8bim")]
    [InlineData("XML:com.adobe.xmp")]
    [InlineData("xml:com.adobe.xmp")]
    [InlineData("exif:Orientation")]
    [InlineData("EXIF:orientation")]
    [InlineData("tiff:Orientation")]
    [InlineData("TIFF:orientation")]
    public void Cut_TextThatTurnsOrColoursThePicture_IsTheFileItself(string keyword)
    {
        var png = Png(Header, Text(keyword, "6"), Pixels, CompressedText(keyword, "6"), InternationalText(keyword, "6"), End);

        PngText.Cut(png).Should().BeSameAs(png);
    }

    [Fact]
    public void Cut_NoText_IsTheFileItself()
    {
        var png = Png(Header, Chunk("eXIf", 1), Pixels, End);

        PngText.Cut(png).Should().BeSameAs(png);
    }

    [Fact]
    public void Cut_OtherText_IsDroppedWhereverItIs()
        => PngText.Cut(Png(
                Header, Text("Comment", "a"), Chunk("gAMA", 7), CompressedText("raw profile type exif", "b"), InternationalText("Comment", "c"),
                Pixels, Chunk("tEXt"), Chunk("tEXt", [.. "exif:Orientation"u8]), Text(Exif, "d"), CompressedText("Comment", "e"), Text("", "f"), End))
            .Should().Equal(Png(Header, Chunk("gAMA", 7), Pixels, Text(Exif, "d"), End));

    [Fact]
    public void Cut_BytesAfterTheEndChunk_AreDroppedWithTheText()
        => PngText.Cut(Png(Header, Text("Comment", "a"), Pixels, End, Text(Exif, "b")))
            .Should().Equal(Png(Header, Pixels, End));

    [Fact]
    public void Cut_TextOfTheWholeBudget_IsKept()
    {
        var png = Png(Header, ExifCosting(PngText.ByteBudget), Pixels, End);

        PngText.Cut(png).Should().BeSameAs(png);
    }

    [Fact]
    public void Cut_TextOverTheBudget_IsDropped()
        => PngText.Cut(Png(Header, ExifCosting(PngText.ByteBudget + 1), Pixels, End)).Should().Equal(Png(Header, Pixels, End));

    [Fact]
    public void Cut_CompressedTextOfTheWholeBudget_IsKept()
    {
        var png = Png(Header, CompressedExifCosting(PngText.ByteBudget), Pixels, End);

        PngText.Cut(png).Should().BeSameAs(png);
    }

    [Fact]
    public void Cut_CompressedTextOverTheBudget_IsDropped()
        => PngText.Cut(Png(Header, CompressedExifCosting(PngText.ByteBudget + 1), Pixels, End)).Should().Equal(Png(Header, Pixels, End));

    [Fact]
    public void Cut_TextsThatFillTheBudgetTogether_AreKept()
    {
        var png = Png(Header, ExifCosting(PngText.ByteBudget - 2000), Pixels, CompressedExifCosting(1000), ExifCosting(1000), End);

        PngText.Cut(png).Should().BeSameAs(png);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cut_TextOverWhatTheLaterOnesLeave_IsTheOnlyOneDropped(bool compressed)
    {
        var later = compressed ? CompressedExifCosting(1000) : ExifCosting(1000);

        PngText.Cut(Png(Header, Text(Exif, "first"), ExifCosting(PngText.ByteBudget - 999), Pixels, later, End))
            .Should().Equal(Png(Header, Text(Exif, "first"), Pixels, later, End));
    }

    [Fact]
    public void Cut_ManyShortTexts_KeepsTheLastWithinTheBudget()
    {
        var text = Text("exif:Orientation", "6");
        var most = PngText.ByteBudget / StoredCost(text);

        PngText.Cut(Png(Header, [.. Enumerable.Repeat(text, most + 1).SelectMany(chunk => chunk)], Pixels, End))
            .Should().Equal(Png(Header, [.. Enumerable.Repeat(text, most).SelectMany(chunk => chunk)], Pixels, End));
    }

    [Fact]
    public void Cut_BrokenCompressedText_IsTheOnlyOneDropped()
        => PngText.Cut(Png(Header, Text(Exif, "a"), Chunk("zTXt", [.. "exif:Orientation"u8, 0, 0, 1, 2, 3, 4]), Pixels, End))
            .Should().Equal(Png(Header, Text(Exif, "a"), Pixels, End));

    [Theory]
    [InlineData("iTXt", "exif:Orientation\0\u0001\0\0\06")]
    [InlineData("iTXt", "exif:Orientation\0")]
    [InlineData("zTXt", "exif:Orientation\0\u0001")]
    [InlineData("zTXt", "exif:Orientation\0")]
    [InlineData("zTXt", "exif:Orientation")]
    public void Cut_TextInACompressionMagickDoesNotRead_IsDropped(string type, string body)
        => PngText.Cut(Png(Header, Chunk(type, Encoding.Latin1.GetBytes(body)), Pixels, End))
            .Should().Equal(Png(Header, Pixels, End));
}
