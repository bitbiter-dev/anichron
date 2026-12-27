using Anichron.Worker.Ingestion.Proxy;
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

    private static byte[] ExifOfBytes(int length) => Text(Exif, LongText(length - KeywordAndNul));

    private static byte[] CompressedExifOfBytes(int length)
    {
        var inflated = length;
        for (var i = 0; i < 5; i++)
            inflated = length - (CompressedText(Exif, LongText(inflated)).Length - 12);
        var chunk = CompressedText(Exif, LongText(inflated));
        (chunk.Length - 12 + inflated).Should().Be(length);
        return chunk;
    }

    [Theory]
    [InlineData("Raw profile type exif")]
    [InlineData("Raw profile type EXIF")]
    [InlineData("Raw profile type APP1")]
    [InlineData("Raw profile type icc")]
    [InlineData("Raw profile type icm")]
    [InlineData("exif:Orientation")]
    [InlineData("tiff:Orientation")]
    public void Cut_TextThatTurnsOrColoursThePicture_IsTheFileItself(string keyword)
    {
        var png = Png(Header, Text(keyword, "6"), Pixels, CompressedText(keyword, "6"), End);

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
                Header, Text("Comment", "a"), Chunk("gAMA", 7), CompressedText("Raw profile type xmp", "b"), InternationalText(Exif, "c"),
                Pixels, Chunk("tEXt"), Chunk("tEXt", [.. "exif:Orientation"u8]), Text(Exif, "d"), CompressedText("Comment", "e"), Text("", "f"), End))
            .Should().Equal(Png(Header, Chunk("gAMA", 7), Pixels, Text(Exif, "d"), End));

    [Fact]
    public void Cut_BytesAfterTheEndChunk_AreDroppedWithTheText()
        => PngText.Cut(Png(Header, Text("Comment", "a"), Pixels, End, Text(Exif, "b")))
            .Should().Equal(Png(Header, Pixels, End));

    [Fact]
    public void Cut_TextOfTheWholeBudget_IsKept()
    {
        var png = Png(Header, ExifOfBytes(PngText.ByteBudget), Pixels, End);

        PngText.Cut(png).Should().BeSameAs(png);
    }

    [Fact]
    public void Cut_TextOverTheBudget_IsDropped()
        => PngText.Cut(Png(Header, ExifOfBytes(PngText.ByteBudget + 1), Pixels, End)).Should().Equal(Png(Header, Pixels, End));

    [Fact]
    public void Cut_CompressedTextOfTheWholeBudget_IsKept()
    {
        var png = Png(Header, CompressedExifOfBytes(PngText.ByteBudget), Pixels, End);

        PngText.Cut(png).Should().BeSameAs(png);
    }

    [Fact]
    public void Cut_CompressedTextOverTheBudget_IsDropped()
        => PngText.Cut(Png(Header, CompressedExifOfBytes(PngText.ByteBudget + 1), Pixels, End)).Should().Equal(Png(Header, Pixels, End));

    [Fact]
    public void Cut_TextsThatFillTheBudgetTogether_AreKept()
    {
        var png = Png(Header, ExifOfBytes(PngText.ByteBudget - 100), Pixels, ExifOfBytes(100), End);

        PngText.Cut(png).Should().BeSameAs(png);
    }

    [Fact]
    public void Cut_TextsOverTheBudgetTogether_KeepsTheLast()
        => PngText.Cut(Png(Header, Text(Exif, "first"), ExifOfBytes(PngText.ByteBudget - 99), Pixels, ExifOfBytes(100), End))
            .Should().Equal(Png(Header, Pixels, ExifOfBytes(100), End));

    [Fact]
    public void Cut_BrokenCompressedText_IsDropped()
        => PngText.Cut(Png(Header, Chunk("zTXt", [.. "exif:Orientation"u8, 0, 0, 1, 2, 3, 4]), Pixels, End))
            .Should().Equal(Png(Header, Pixels, End));
}
