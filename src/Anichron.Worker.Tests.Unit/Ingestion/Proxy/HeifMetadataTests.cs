using Anichron.Worker.Ingestion.Proxy;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class HeifMetadataTests
{
    private static byte[] Entry(byte version, string type)
        => Box("infe", [version, 0, 0, 0], new byte[version == 3 ? 6 : 4], Encoding.ASCII.GetBytes(type), "\0application/rdf+xml\0"u8.ToArray());

    private static byte[] Heif(byte listVersion, params byte[][] entries)
        => [.. Box("ftyp", "heic"u8.ToArray()), .. Box("meta", new byte[4], Box("hdlr", "Exif"u8.ToArray()),
            Box("iinf", [listVersion, 0, 0, 0, .. new byte[listVersion == 0 ? 2 : 4]], [.. entries.SelectMany(entry => entry)])),
            .. Box("mdat", "Exif mime"u8.ToArray())];

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    [InlineData(0, 3)]
    [InlineData(1, 3)]
    public void Strip_ExifAndXmpItems_AreHiddenFromTheDecoder(byte listVersion, byte version)
        => HeifMetadata.Strip(Heif(listVersion, Entry(version, "hvc1"), Entry(version, "Exif"), Entry(version, "mime"), Entry(version, "grid")))
            .Should().BeEquivalentTo(new BarePicture(Heif(listVersion, Entry(version, "hvc1"), Entry(version, "skip"), Entry(version, "skip"), Entry(version, "grid"))));

    [Fact]
    public void Strip_NoMetadata_IsTheFileItself()
    {
        var heif = Heif(0, Entry(2, "hvc1"));

        HeifMetadata.Strip(heif).File.Should().BeSameAs(heif);
    }

    [Fact]
    public void Strip_TheOriginal_StaysAsItWas()
    {
        var heif = Heif(0, Entry(2, "Exif"));

        HeifMetadata.Strip(heif);

        heif.Should().Equal(Heif(0, Entry(2, "Exif")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("00000000")]
    [InlineData("02")]
    public void Strip_ListOrEntryTooShortForAType_HidesNothing(string content)
    {
        var heif = Box("meta", new byte[4], Box("iinf", Hex(content)), Box("iinf", new byte[6], Box("infe", Hex(content))));

        HeifMetadata.Strip(heif).File.Should().BeSameAs(heif);
    }
}
