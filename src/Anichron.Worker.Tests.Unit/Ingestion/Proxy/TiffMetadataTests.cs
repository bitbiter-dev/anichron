using Anichron.Worker.Ingestion.Proxy;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class TiffMetadataTests
{
    private const string Width = "0100 0003 00000001 00080000 ";
    private const string Orientation = "0112 0003 00000001 00030000 ";
    private const string Description = "010E 0002 00000001 41000000 ";
    private const string Artist = "013B 0002 00000001 41000000 ";
    private const string Private = "C6F8 0001 00000001 41000000 ";
    private const string Exif = "8769 0004 00000001 00000008 ";

    private static byte[] Tiff(string entries, int count, string after) => Hex($"4D4D002A 00000008 {count:X4} {entries}{after}");

    [Fact]
    public void Strip_TagsThePictureDoesNotNeed_AreTakenOutOfTheDirectory()
        => TiffMetadata.Strip(Tiff(Width + Description + Orientation + Artist + Exif + Private, 6, "00000000 AABB"))
            .Should().BeEquivalentTo(new BarePicture(Tiff(Width + Orientation, 2, "00000000 " + new string('0', 96) + "AABB"), 3));

    [Fact]
    public void Strip_LittleEndian_TakesTheTagsOutToo()
        => Convert.ToHexString(TiffMetadata.Strip(Hex("49492A00 08000000 0200 0E01 0200 01000000 41000000 0001 0300 01000000 08000000 00000000")).File)
            .Should().Be("49492A00080000000100000103000100000008000000" + new string('0', 32));

    [Fact]
    public void Strip_FurtherPictures_AreCutOff()
        => TiffMetadata.Strip(Tiff(Width, 1, "00000040 AABB")).File.Should().Equal(Tiff(Width, 1, "00000000 AABB"));

    [Theory]
    [InlineData("")]
    [InlineData("0000")]
    public void Strip_FileThatEndsWithItsDirectory_KeepsItsLength(string after)
        => TiffMetadata.Strip(Tiff(Width + Private, 2, after)).File.Should().Equal(Tiff(Width, 1, new string('0', 24) + after));

    [Fact]
    public void Strip_TheOriginal_StaysAsItWas()
    {
        var tiff = Tiff(Width + Private, 2, "00000040");

        TiffMetadata.Strip(tiff);

        tiff.Should().Equal(Tiff(Width + Private, 2, "00000040"));
    }

    [Theory]
    [InlineData("4D4D002A 00000008 0002 0100 0003 00000001 00080000 0112 0003 00000001 000300")]
    [InlineData("4D4D002A FFFFFFFF")]
    [InlineData("4D4D002A 0000")]
    [InlineData("4D4D002A")]
    public void Strip_CutDirectory_IsTheFileItself(string hex)
    {
        var tiff = Hex(hex);

        TiffMetadata.Strip(tiff).Should().BeEquivalentTo(new BarePicture(tiff));
    }

    [Theory]
    [InlineData(254)]
    [InlineData(255)]
    [InlineData(256)]
    [InlineData(259)]
    [InlineData(262)]
    [InlineData(266)]
    [InlineData(273)]
    [InlineData(274)]
    [InlineData(277)]
    [InlineData(284)]
    [InlineData(290)]
    [InlineData(293)]
    [InlineData(296)]
    [InlineData(317)]
    [InlineData(320)]
    [InlineData(322)]
    [InlineData(325)]
    [InlineData(332)]
    [InlineData(334)]
    [InlineData(338)]
    [InlineData(341)]
    [InlineData(347)]
    [InlineData(512)]
    [InlineData(521)]
    [InlineData(529)]
    [InlineData(532)]
    [InlineData(32995)]
    [InlineData(32998)]
    [InlineData(34675)]
    [InlineData(37439)]
    [InlineData(50674)]
    public void Strip_TagOfThePicture_IsKept(int tag)
    {
        var tiff = Tiff($"{tag:X4} 0003 00000001 00010000 ", 1, "00000000");

        TiffMetadata.Strip(tiff).File.Should().Equal(tiff);
    }

    [Theory]
    [InlineData(253)]
    [InlineData(260)]
    [InlineData(261)]
    [InlineData(263)]
    [InlineData(265)]
    [InlineData(267)]
    [InlineData(272)]
    [InlineData(275)]
    [InlineData(276)]
    [InlineData(285)]
    [InlineData(289)]
    [InlineData(294)]
    [InlineData(295)]
    [InlineData(297)]
    [InlineData(316)]
    [InlineData(321)]
    [InlineData(326)]
    [InlineData(331)]
    [InlineData(333)]
    [InlineData(335)]
    [InlineData(337)]
    [InlineData(342)]
    [InlineData(346)]
    [InlineData(348)]
    [InlineData(511)]
    [InlineData(522)]
    [InlineData(528)]
    [InlineData(533)]
    [InlineData(700)]
    [InlineData(32994)]
    [InlineData(32999)]
    [InlineData(33723)]
    [InlineData(34377)]
    [InlineData(34674)]
    [InlineData(34676)]
    [InlineData(37438)]
    [InlineData(37440)]
    [InlineData(50673)]
    [InlineData(50675)]
    public void Strip_AnyOtherTag_IsTakenOut(int tag)
        => TiffMetadata.Strip(Tiff($"{tag:X4} 0003 00000001 00010000 ", 1, "00000000")).File
            .Should().Equal(Tiff("", 0, new string('0', 32)));

    private static byte[] With(params (int Tag, byte[] Data)[] tags)
    {
        var at = 14 + (12 * tags.Length);
        var entries = new StringBuilder();
        foreach (var (tag, data) in tags)
        {
            entries.Append(System.Globalization.CultureInfo.InvariantCulture, $"{tag:X4}0001{data.Length:X8}{at:X8}");
            at += data.Length;
        }

        return [.. Tiff(entries.ToString(), tags.Length, "00000000"), .. tags.SelectMany(tag => tag.Data)];
    }

    private static byte[] Xmp(int orientation) => Encoding.ASCII.GetBytes(PngParts.Xmp(orientation));

    [Fact]
    public void Strip_Xmp_GivesItsOrientation()
        => TiffMetadata.Strip(With((700, Xmp(6)), (34377, PngParts.Photoshop(1039, [1, 2])))).Orientation.Should().Be(6);

    [Fact]
    public void Strip_XmpAndPhotoshopResources_GivesTheOrientationOfTheResources()
        => TiffMetadata.Strip(With((700, Xmp(6)), (34377, PngParts.Photoshop(1058, PngParts.ExifOrientation(8))))).Orientation.Should().Be(8);

    [Fact]
    public void Strip_ItsOwnOrientationAndXmp_GivesItsOwn()
    {
        var xmp = Xmp(1);
        var entry = $"02BC 0001 {xmp.Length:X8} 00000026 ";

        TiffMetadata.Strip([.. Tiff("0112 0003 00000001 00060000 " + entry, 2, "00000000"), .. xmp]).Orientation.Should().Be(6);
    }

    [Fact]
    public void Strip_XmpThatEndsBeforeItsOrientation_GivesNone()
    {
        var tiff = With((700, Xmp(6)));
        tiff[17] = 60;

        TiffMetadata.Strip(tiff).Orientation.Should().BeNull();
    }

    [Fact]
    public void Strip_XmpLongerThanTheFile_IsReadToItsEnd()
    {
        var tiff = With((700, Xmp(6)));
        tiff[14] = 0xFF;

        TiffMetadata.Strip(tiff).Orientation.Should().Be(6);
    }
}
