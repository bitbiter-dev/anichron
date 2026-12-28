using Anichron.Worker.Ingestion.Proxy;
using static Anichron.Worker.Tests.Unit.Ingestion.HeifItems;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class HeifCodecTests
{
    private static byte[] Heif(string types, byte entryVersion = 2)
        => File([.. types.Split(',').Select(type => new Item(type, Box("mdat")))], entryVersion: entryVersion);

    [Theory]
    [InlineData("hvc1")]
    [InlineData("hvc1,hvc1,grid")]
    [InlineData("hvc1,iovl")]
    [InlineData("hvc1,iden")]
    [InlineData("hvc1,tmap")]
    [InlineData("Exif,mime,hvc1")]
    public void IsHevcAlone_OnlyHevcPictures_IsTrue(string types)
        => HeifCodec.IsHevcAlone(Heif(types)).Should().BeTrue();

    [Theory]
    [InlineData("av01")]
    [InlineData("av01,grid")]
    [InlineData("hvc1,av01")]
    [InlineData("av01,hvc1")]
    [InlineData("hvc1,vvc1")]
    [InlineData("hvc1,????")]
    [InlineData("grid,Exif")]
    public void IsHevcAlone_AnotherCodecOrNoneKnown_IsFalse(string types)
        => HeifCodec.IsHevcAlone(Heif(types)).Should().BeFalse();

    [Fact]
    public void IsHevcAlone_LongItemIds_ReadsTheTypes()
        => HeifCodec.IsHevcAlone(Heif("hvc1,grid", entryVersion: 3)).Should().BeTrue();

    [Fact]
    public void IsHevcAlone_AnItemThatNamesNoType_IsFalse()
        => HeifCodec.IsHevcAlone(Heif("hvc1", entryVersion: 1)).Should().BeFalse();

    [Fact]
    public void IsHevcAlone_AnotherCodecInASecondMetaBox_IsFalse()
        => HeifCodec.IsHevcAlone([.. Heif("hvc1"), .. Heif("av01")]).Should().BeFalse();

    [Fact]
    public void IsHevcAlone_NoItems_IsFalse()
        => HeifCodec.IsHevcAlone([]).Should().BeFalse();
}
