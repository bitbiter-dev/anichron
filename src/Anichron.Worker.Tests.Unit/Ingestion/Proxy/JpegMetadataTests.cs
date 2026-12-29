using Anichron.Worker.Ingestion.Proxy;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;
using static Anichron.Worker.Tests.Unit.Ingestion.JpegParts;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class JpegMetadataTests
{
    private const string Table = "FFDB 0003 01 ";
    private const string Scan = "FFDA 0003 01 A1FF00A2FFD0A3 ";
    private const string End = "FFD9 ";

    private static byte[] Exif(byte orientation) => Segment(0xE1, PngParts.ExifOrientation(orientation));

    private static byte[] Xmp(int orientation) => Segment(0xE1, [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. Encoding.ASCII.GetBytes(PngParts.Xmp(orientation))]);

    private static byte[] Picture => Hex(Table + Scan + End);

    [Fact]
    public void Strip_CommentsAndApplicationSegments_AreDroppedWhereverTheyAre()
    {
        byte[] metadata = [.. Segment(0xFE, "A"u8.ToArray()), .. Segment(0xE1, 1), .. Segment(0xE2, 2), .. Segment(0xED, 3), .. Segment(0xEF, 4)];

        JpegMetadata.Strip(Jpeg(metadata, Hex(Table), metadata, Hex(Scan), metadata, Hex(Scan), metadata, Hex(End)))
            .Should().BeEquivalentTo(new BarePicture(Jpeg(Hex(Table), Hex(Scan), Hex(Scan), Hex(End))));
    }

    [Fact]
    public void Strip_WhatTheColoursNeed_IsTheFileItself()
    {
        var jpeg = Jpeg(Segment(0xE0, [.. "JFIF\0"u8]), Segment(0xE2, [.. "ICC_PROFILE\0"u8, 1, 1, 9]), Segment(0xEE, [.. "Adobe"u8]), Picture);

        JpegMetadata.Strip(jpeg).File.Should().BeSameAs(jpeg);
    }

    [Fact]
    public void Strip_MoreProfileSegmentsThanAProfileHas_KeepsAsManyAsItHas()
    {
        var segment = Segment(0xE2, [.. "ICC_PROFILE\0"u8, 1, 1]);

        JpegMetadata.Strip(Jpeg([.. Enumerable.Repeat(segment, 256), Picture])).File
            .Should().Equal(Jpeg([.. Enumerable.Repeat(segment, 255), Picture]));
    }

    [Fact]
    public void Strip_FillBytesBeforeAComment_AreDroppedWithIt()
        => JpegMetadata.Strip(Jpeg(Hex("FFFF"), Segment(0xFE, "A"u8.ToArray()), Picture)).File.Should().Equal(Jpeg(Picture));

    [Theory]
    [InlineData("FFFE 0000")]
    [InlineData("FFFE 0001")]
    [InlineData("FFFE 0002")]
    public void Strip_CommentWithoutABody_IsDroppedWithItsLength(string comment)
        => JpegMetadata.Strip(Jpeg(Hex(comment), Picture)).File.Should().Equal(Jpeg(Picture));

    [Theory]
    [InlineData("FF02 FFFF")]
    [InlineData("FFBF FFFF")]
    [InlineData("FFD7 FFFF")]
    [InlineData("FF01 FFFF")]
    public void Strip_CommentBehindAMarkerWithoutALength_IsDropped(string marker)
        => JpegMetadata.Strip(Jpeg(Hex(marker[..4]), Hex("00FF00"), Segment(0xFE, "A"u8.ToArray()), Picture)).File
            .Should().Equal(Jpeg(Hex(marker[..4]), Hex("00FF00"), Picture));

    [Theory]
    [InlineData("FFC0 0007 FFFE 0002 41")]
    [InlineData("FFDB 0007 FFFE 0002 41")]
    public void Strip_CommentInsideAnotherSegment_IsNone(string segment)
    {
        var jpeg = Jpeg(Hex(segment), Picture);

        JpegMetadata.Strip(jpeg).File.Should().BeSameAs(jpeg);
    }

    [Fact]
    public void Strip_BytesAfterTheEnd_AreKept()
    {
        var jpeg = Jpeg(Picture, Segment(0xFE, "A"u8.ToArray()), Exif(6));

        JpegMetadata.Strip(jpeg).Should().Be(new BarePicture(jpeg));
    }

    [Fact]
    public void Strip_ExifAndXmp_GivesTheOrientationOfTheFirstExif()
        => JpegMetadata.Strip(Jpeg(Exif(3), Exif(6), Xmp(8), Picture)).Orientation.Should().Be(3);

    [Theory]
    [InlineData("")]
    [InlineData("junk")]
    public void Strip_AnExifWithoutATiffBesideAnother_GivesTheOrientationOfTheOther(string held)
    {
        var empty = Segment(0xE1, [.. "Exif\0\0"u8, .. Encoding.ASCII.GetBytes(held)]);

        JpegMetadata.Strip(Jpeg(Exif(3), empty, Picture)).Orientation.Should().Be(3);
        JpegMetadata.Strip(Jpeg(empty, Exif(3), Xmp(8), Picture)).Orientation.Should().Be(3);
    }

    [Fact]
    public void Strip_OnlyXmp_GivesItsOrientation()
        => JpegMetadata.Strip(Jpeg(Xmp(8), Picture)).Orientation.Should().Be(8);

    private static byte[] Photoshop(params byte[] blocks) => Segment(0xED, [.. "Photoshop 3.0\0"u8, .. blocks]);

    [Fact]
    public void Strip_PhotoshopBlocksOverSeveralSegments_AreReadAsOne()
    {
        byte[] blocks = [.. PngParts.Photoshop(1039, [1, 2]), .. PngParts.Photoshop(1058, PngParts.ExifOrientation(6))];

        JpegMetadata.Strip(Jpeg(Photoshop(blocks[..20]), Segment(0xED, 200), Photoshop(blocks[20..]), Picture))
            .Should().BeEquivalentTo(new BarePicture(Jpeg(Picture), 6, [1, 2]));
    }

    [Fact]
    public void Strip_PhotoshopBlocksAfterOneOfAnotherSignature_AreRead()
    {
        byte[] other = [.. "MeSa"u8, .. PngParts.Photoshop(1058, PngParts.ExifOrientation(3))[4..]];

        JpegMetadata.Strip(Jpeg(Photoshop([.. other, .. PngParts.Photoshop(1039, [1, 2]), .. PngParts.Photoshop(1058, PngParts.ExifOrientation(6))]), Picture))
            .Should().BeEquivalentTo(new BarePicture(Jpeg(Picture), 6, [1, 2]));
    }

    [Fact]
    public void Strip_PhotoshopBlocksInAnotherSegment_AreNotRead()
        => JpegMetadata.Strip(Jpeg(Segment(0xEC, Photoshop(PngParts.Photoshop(1058, PngParts.ExifOrientation(6)))[4..]), Picture)).Orientation.Should().BeNull();

    [Fact]
    public void Strip_ExifInAnotherSegment_GivesNoOrientation()
        => JpegMetadata.Strip(Jpeg(Segment(0xE3, PngParts.ExifOrientation(6)), Segment(0xE3, Xmp(6)[4..]), Picture)).Orientation.Should().BeNull();
}
