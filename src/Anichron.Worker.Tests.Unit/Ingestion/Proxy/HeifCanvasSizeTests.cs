using Anichron.Worker.Ingestion.Proxy;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class HeifCanvasSizeTests
{
    private const string unreadable = "The canvas of a composed HEIF image cannot be read.";

    private static byte[] Infe(string idAndProtection, string type, byte version = 2)
        => Box("infe", [version, 0, 0, 0], Hex(idAndProtection), System.Text.Encoding.ASCII.GetBytes(type), [0]);

    private static byte[] Iinf(params byte[][] entries) => Box("iinf", [[0, 0, 0, 0, 0, (byte)entries.Length], .. entries]);

    private static byte[] Iloc(string hex) => Box("iloc", Hex(hex));

    private static byte[] Idat(string hex) => Box("idat", Hex(hex));

    private static byte[] Meta(params byte[][] boxes) => Box("meta", [[0, 0, 0, 0], .. boxes]);

    private static byte[] Grid => Iinf(Infe("0001 0000", "grid"));

    // One item (1) in idat, 4-byte offset and length: 8 bytes at 0.
    private const string inItemData = "01000000 4400 0001 0001 0001 0000 0001 00000000 00000008";

    private static ulong Pixels(params byte[][] metaBoxes) => HeifCanvasSize.LargestPixels(Meta(metaBoxes));

    private static void ShouldBeUnreadable(params byte[][] metaBoxes)
    {
        var act = () => Pixels(metaBoxes);

        act.Should().Throw<UnreadableImageException>().WithMessage(unreadable);
    }

    [Theory]
    [InlineData("grid", "00000101 001E 0014", 600)]
    [InlineData("grid", "00010101 00030000 00020000", 25769803776)]
    [InlineData("grid", "00020101 001E 0014", 600)]
    [InlineData("iovl", "0000 0001000200030004 001E 0014", 600)]
    [InlineData("iovl", "0001 0001000200030004 00030000 00020000", 25769803776)]
    [InlineData("grid", "00010101 FFFFFFFF FFFFFFFF", 18446744065119617025)]
    [InlineData("hvc1", "00010101 00030000 00020000", 0)]
    public void LargestPixels_Item_IsItsCanvas(string type, string data, ulong pixels)
        => Pixels(
            Iinf(Infe("0001 0000", type)),
            Iloc($"01000000 4400 0001 0001 0001 0000 0001 00000000 {Hex(data).Length:X8}"),
            Idat(data)).Should().Be(pixels);

    [Fact]
    public void LargestPixels_DataInTheFile_IsReadFromTheFilesStart()
    {
        var meta = Meta(Grid, Iloc("00000000 4440 0001 0001 0000 00000008 0001 00000004 00000008"));
        byte[] file = [.. Box("ftyp", Hex("FFFFFFFF 00000101 001E 0014 FFFF")), .. meta];

        HeifCanvasSize.LargestPixels(file).Should().Be(600);
    }

    [Theory]
    [InlineData("02000000 4400 00000001 00000001 0001 0000 0001 00000000 00000008")]
    [InlineData("01000000 8800 0001 0001 0001 0000 0001 0000000000000000 0000000000000008")]
    [InlineData("01000000 0480 0001 0001 0001 0000 0000000000000000 0001 00000008")]
    [InlineData("01000000 4404 0001 0001 0001 0000 0001 FFFFFFFF 00000000 00000008")]
    [InlineData("00000000 4404 0000")]
    public void LargestPixels_EveryLocationLayout_IsRead(string iloc)
        => Pixels(Grid, Iloc(iloc), Idat("00000101 001E 0014")).Should().Be(iloc.EndsWith("0000", StringComparison.Ordinal) ? 0ul : 600ul);

    [Fact]
    public void LargestPixels_Version0WithReservedIndexSize_ReadsNoIndex()
    {
        var grid = Hex("00000101 001E 0014");

        HeifCanvasSize.LargestPixels([.. Box("free", grid), .. Meta(Grid, Iloc("00000000 4404 0001 0001 0000 0001 00000008 00000008"))])
            .Should().Be(600);
    }

    [Fact]
    public void LargestPixels_ItemNumberOf32Bits_IsRead()
        => Pixels(
            Iinf(Infe("00010001 0000", "grid", version: 3)),
            Iloc("02000000 4400 00000001 00010001 0001 0000 0001 00000000 00000008"),
            Idat("00000101 001E 0014")).Should().Be(600);

    [Fact]
    public void LargestPixels_ItemListWith32BitCount_IsRead()
        => Pixels(
            Box("iinf", [1, 0, 0, 0, 0, 0, 0, 1], Infe("0001 0000", "grid")),
            Iloc(inItemData),
            Idat("00000101 001E 0014")).Should().Be(600);

    [Fact]
    public void LargestPixels_OldEntryWithoutAType_IsSteppedOver()
        => Pixels(
            Iinf(Infe("0001 0000", "grid", version: 1), Box("infe", [0, 0, 0, 0]), Infe("0002 0000", "grid")),
            Iloc("01000000 4400 0002 0001 0001 0000 0001 00000000 00000008 0002 0001 0000 0001 00000008 00000008"),
            Idat("00000101 0100 0100 00000101 001E 0014")).Should().Be(600);

    [Fact]
    public void LargestPixels_SeveralItems_IsTheLargestCanvas()
        => Pixels(
            Iinf(Infe("0001 0000", "hvc1"), Infe("0002 0000", "grid"), Infe("0003 0000", "grid"), Infe("0004 0000", "grid")),
            Iloc("""
                01000000 4400 0004
                0001 0000 0000 0002 00000000 00000000 00000000 00000000
                0002 0001 0000 0001 00000000 00000008
                0003 0001 0000 0001 00000008 00000008
                0004 0001 0000 0001 00000010 00000008
                """.ReplaceLineEndings("")),
            Idat("00000101 0002 0003 00000101 001E 0014 00000101 0004 0005")).Should().Be(600);

    [Fact]
    public void LargestPixels_ItemListedAsGridAndOverlay_IsTheLargerReading()
        => Pixels(
            Iinf(Infe("0001 0000", "iovl"), Infe("0001 0000", "grid")),
            Iloc("01000000 4400 0001 0001 0001 0000 0001 00000000 0000000E"),
            Idat("0000 0101 0002 0003 0000 001E 0014")).Should().Be(600);

    private static byte[][] Entries(int count, string type) => [.. Enumerable.Repeat(Infe("0001 0000", type), count)];

    private static byte[] LongIinf(params byte[][] entries)
        => Box("iinf", [[0, 0, 0, 0, (byte)(entries.Length >> 8), (byte)entries.Length], .. entries]);

    [Theory]
    [InlineData("00000000 03E8", 600)]
    [InlineData("01000000 000003E8", 600)]
    [InlineData("00000000 03E9", null)]
    [InlineData("01000000 000003E9", null)]
    [InlineData("01000000 FFFFFFFF", null)]
    public void LargestPixels_ItemCountTheListDeclares_IsHeldToWhatTheDecoderReads(string countHex, int? pixels)
    {
        var act = () => Pixels(Box("iinf", Hex(countHex), Infe("0001 0000", "grid")), Iloc(inItemData), Idat("00000101 001E 0014"));

        if (pixels is null)
            act.Should().Throw<UnreadableImageException>().WithMessage("The HEIF lists more than the 1000 items its decoder reads.");
        else
            act().Should().Be((ulong)pixels);
    }

    [Fact]
    public void LargestPixels_AsManyItemsAsTheDecoderReads_IsTheCanvas()
        => Pixels(
            LongIinf(Entries(600, "grid")),
            LongIinf(Entries(400, "hvc1")),
            Iloc(inItemData),
            Idat("00000101 001E 0014")).Should().Be(600);

    [Theory]
    [InlineData("grid")]
    [InlineData("hvc1")]
    public void LargestPixels_MoreItemsThanTheDecoderReads_IsUnreadable(string type)
    {
        var act = () => Pixels(LongIinf(Entries(600, type)), LongIinf(Entries(401, type)), Iloc(inItemData), Idat("00000101 001E 0014"));

        act.Should().Throw<UnreadableImageException>().WithMessage("The HEIF lists more than the 1000 items its decoder reads.");
    }

    [Theory]
    [InlineData(1000, 600)]
    [InlineData(1001, null)]
    public void LargestPixels_LocationCount_IsHeldToWhatTheDecoderReads(int items, int? pixels)
    {
        var locations = string.Concat(Enumerable.Repeat("0001 0001 0000 0001 00000000 00000008", items));
        var act = () => Pixels(Grid, Iloc($"01000000 4400 {items:X4} {locations}"), Idat("00000101 001E 0014"));

        if (pixels is null)
            act.Should().Throw<UnreadableImageException>().WithMessage("The HEIF lists more than the 1000 items its decoder reads.");
        else
            act().Should().Be((ulong)pixels);
    }

    [Fact]
    public void LargestPixels_ItemsOfSeveralMetaBoxes_AreCountedApart()
    {
        var meta = Meta(LongIinf(Entries(600, "grid")), Iloc(inItemData), Idat("00000101 001E 0014"));

        HeifCanvasSize.LargestPixels([.. meta, .. meta]).Should().Be(600);
    }

    [Fact]
    public void LargestPixels_BoxSmallerThanItsHeaderBeforeTheItems_IsUnreadable()
    {
        var act = () => Pixels(SevenByteBox, Grid, Iloc(inItemData), Idat("00000101 C350 C350"));

        act.Should().Throw<UnreadableImageException>().WithMessage(SmallerThanItsHeader);
    }

    [Fact]
    public void LargestPixels_SeveralMetaBoxes_IsTheLargestCanvas()
    {
        static byte[] MetaWith(string canvas) => Meta(Grid, Iloc(inItemData), Idat($"00000101 {canvas}"));

        HeifCanvasSize.LargestPixels([.. MetaWith("0002 0003"), .. MetaWith("001E 0014"), .. MetaWith("0004 0005")]).Should().Be(600);
    }

    [Fact]
    public void LargestPixels_CanvasSplitOverExtents_IsPutTogether()
        => Pixels(
            Grid,
            Iloc("01000000 4400 0001 0001 0001 0000 0002 00000004 00000005 00000000 00000003"),
            Idat("1E0014 FF 00000101 00")).Should().Be(600);

    [Fact]
    public void LargestPixels_DataLongerThanTheHeader_IsRead()
        => Pixels(
            Grid,
            Iloc("01000000 4400 0001 0001 0001 0000 0001 00000000 00000018"),
            Idat("00000101 001E 0014 00000000000000000000000000000000")).Should().Be(600);

    [Theory]
    [InlineData("01000000 4400 0001 0001 0002 0000 0001 00000000 00000008")]
    [InlineData("01000000 4400 0001 0001 0001 0000 0001 00000000 00000000")]
    [InlineData("01000000 4400 0001 0001 0001 0000 0001 00000001 00000008")]
    [InlineData("01000000 4400 0001 0001 0001 0000 0001 00000000 00000007")]
    [InlineData("01000000 4480 0001 0001 0001 0000 FFFFFFFFFFFFFFFF 0001 00000001 00000008")]
    [InlineData("01000000 4300 0001 0001 0001 0000 0001 00000000 000008")]
    [InlineData("01000000 4400 0001 0001 0001 0000 0000")]
    [InlineData("01000000 4400 0001 0001 0001 0000 0001 00000000")]
    [InlineData("01000000 4400 0001 0002 0001 0000 0001 00000000")]
    [InlineData("0100")]
    public void LargestPixels_CanvasThatCannotBeFound_IsUnreadable(string iloc)
        => ShouldBeUnreadable(Grid, Iloc(iloc), Idat("00000101 001E 0014"));

    [Fact]
    public void LargestPixels_SeveralItemDataBoxes_IsUnreadable()
        => ShouldBeUnreadable(Grid, Iloc(inItemData), Idat("00000101 001E 0014"), Idat("00000101 001E 0014"));

    [Fact]
    public void LargestPixels_NoItemData_IsUnreadable() => ShouldBeUnreadable(Grid, Iloc(inItemData));

    [Theory]
    [InlineData("")]
    [InlineData("00000000")]
    [InlineData("0000000000")]
    [InlineData("0100000000")]
    [InlineData("0000000000010000000C696E666502000000")]
    public void LargestPixels_ItemListCutShort_IsUnreadable(string iinf)
    {
        var act = () => Pixels(Box("iinf", Hex(iinf)));

        act.Should().Throw<UnreadableImageException>().WithMessage("A HEIF's list of its items is cut short.");
    }

    [Theory]
    [InlineData("000000000000")]
    [InlineData("0100000000000000")]
    [InlineData("000000000001 00000014 696E6665 02000000 0001 0000 68766331")]
    public void LargestPixels_ItemListThatEndsWithItsLastField_IsRead(string iinf)
        => Pixels(Box("iinf", Hex(iinf))).Should().Be(0);

    [Theory]
    [InlineData(500, 600)]
    [InlineData(501, null)]
    public void LargestPixels_PlacesOfSeveralLists_AreCountedTogether(int items, int? pixels)
    {
        var list = Iloc($"01000000 4400 {items:X4} {string.Concat(Enumerable.Repeat("0001 0001 0000 0001 00000000 00000008", items))}");
        var act = () => Pixels(Grid, list, list, Idat("00000101 001E 0014"));

        if (pixels is null)
            act.Should().Throw<UnreadableImageException>().WithMessage("The HEIF lists more than the 1000 items its decoder reads.");
        else
            act().Should().Be((ulong)pixels);
    }

    [Fact]
    public void LargestPixels_NothingComposed_ReadsNoLocations()
        => Pixels(Iinf(Infe("0001 0000", "hvc1")), Iloc("01")).Should().Be(0);

    [Fact]
    public void LargestPixels_NoMeta_IsZero() => HeifCanvasSize.LargestPixels(Box("ftyp", "heic"u8.ToArray())).Should().Be(0);
}
