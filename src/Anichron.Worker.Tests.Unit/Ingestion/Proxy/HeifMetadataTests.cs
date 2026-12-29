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

    [Fact]
    public void Strip_EntryThatNamesNoTypeOrBoxOfAnotherKind_StaysAsItWas()
    {
        var heif = Heif(0, Entry(1, "Exif"), Box("free", Entry(2, "Exif")[8..]));

        HeifMetadata.Strip(heif).File.Should().BeSameAs(heif);
    }

    [Fact]
    public void Strip_SeveralMetaBoxes_HidesTheItemsOfEach()
        => HeifMetadata.Strip([.. Heif(0, Entry(2, "Exif")), .. Heif(1, Entry(3, "mime"))]).File
            .Should().Equal([.. Heif(0, Entry(2, "skip")), .. Heif(1, Entry(3, "skip"))]);

    [Theory]
    [InlineData("")]
    [InlineData("00000000")]
    [InlineData("02")]
    public void Strip_ListTooShortForItsCount_IsRefused(string content) => ShouldBeCutShort(Box("iinf", Hex(content)));

    [Theory]
    [InlineData("")]
    [InlineData("02000000 0001 0000 457869")]
    [InlineData("03000000 00000001 0000 457869")]
    public void Strip_EntryTooShortForAType_IsRefused(string content) => ShouldBeCutShort(Box("iinf", new byte[6], Box("infe", Hex(content))));

    private static void ShouldBeCutShort(byte[] list)
        => FluentActions.Invoking(() => HeifMetadata.Strip(Box("meta", new byte[4], list)))
            .Should().Throw<UnreadableImageException>().WithMessage("A HEIF's list of its items is cut short.");
}
