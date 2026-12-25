using Anichron.Worker.Ingestion.Proxy;
using System.Buffers.Binary;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class HeifCodedSizeTests
{
    private static byte[] LargeBox(string type, ulong size, byte[] body)
    {
        var length = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(length, size);
        return [0, 0, 0, 1, .. Encoding.ASCII.GetBytes(type), .. length, .. body];
    }

    private static byte[] Version => [0, 0, 0, 0];

    private static byte[] Ispe(uint width, uint height) => Box("ispe", Version, UInt32(width), UInt32(height));

    private static byte[] Heif(params byte[][] properties)
        => [.. Box("ftyp", "heic"u8.ToArray()), .. Box("meta", Version, Box("iprp", Box("ipco", properties)))];

    [Fact]
    public void LargestPixels_SeveralImages_IsTheLargest()
        => HeifCodedSize.LargestPixels(Heif(Ispe(5, 7), Box("hvcC", [1, 2]), Ispe(30, 20), Ispe(3, 4))).Should().Be(600);

    [Fact]
    public void LargestPixels_LargestSizeAHeaderCanDeclare_DoesNotOverflow()
        => HeifCodedSize.LargestPixels(Heif(Ispe(uint.MaxValue, uint.MaxValue))).Should().Be(18446744065119617025);

    [Fact]
    public void LargestPixels_IspeOutsideTheProperties_IsNotRead()
        => HeifCodedSize.LargestPixels([.. Ispe(30, 20), .. Box("meta", Version, Ispe(30, 20)), .. Heif(Ispe(2, 3))]).Should().Be(6);

    [Fact]
    public void LargestPixels_BoxWithA64BitSize_IsRead()
    {
        var properties = Box("iprp", Box("ipco", Ispe(30, 20)));

        HeifCodedSize.LargestPixels(LargeBox("meta", (ulong)(16 + 4 + properties.Length), [.. Version, .. properties])).Should().Be(600);
    }

    [Fact]
    public void LargestPixels_EmptyBoxWithA64BitSize_IsSteppedOver()
        => HeifCodedSize.LargestPixels([.. LargeBox("free", 16, []), .. Heif(Ispe(30, 20))]).Should().Be(600);

    [Fact]
    public void LargestPixels_LastBoxRunningToTheEnd_IsRead()
    {
        var meta = Box("meta", Version, Box("iprp", Box("ipco", Ispe(30, 20))));
        UInt32(0).CopyTo(meta, 0);

        HeifCodedSize.LargestPixels(meta).Should().Be(600);
    }

    private static Action Reading(byte[] heif) => () => HeifCodedSize.LargestPixels(heif);

    private static void ShouldDeclareNoSize(byte[] heif)
        => Reading(heif).Should().Throw<UnreadableImageException>().WithMessage("The HEIF declares no coded size.");

    [Theory]
    [InlineData("")]
    [InlineData("00000000")]
    [InlineData("000000086D657461")]
    [InlineData("0000000C6D65746100000000")]
    [InlineData("0000000A6D6574610000")]
    public void LargestPixels_NoImage_IsUnreadable(string hex) => ShouldDeclareNoSize(Convert.FromHexString(hex));

    [Fact]
    public void LargestPixels_ImageOfNoPixels_IsUnreadable() => ShouldDeclareNoSize(Heif(Ispe(0, 20), Ispe(30, 0)));

    [Fact]
    public void LargestPixels_BoxCutShortAfterAnImage_IsIncomplete()
        => Reading([.. Heif(Ispe(30, 20)), .. UInt32(500), .. "free"u8]).Should().Throw<IncompleteImageException>();

    public static TheoryData<string> Levels() => ["", "meta", "iprp", "ipco"];

    [Theory]
    [MemberData(nameof(Levels))]
    public void LargestPixels_BoxSmallerThanItsHeaderBeforeTheImage_IsUnreadable(string level)
    {
        byte[] small = [0, 0, 0, 7, (byte)'f', (byte)'r', (byte)'e'];
        var properties = Box("ipco", level == "ipco" ? small : [], Ispe(30, 20));
        var iprp = Box("iprp", level == "iprp" ? small : [], properties);
        var meta = Box("meta", Version, level == "meta" ? small : [], iprp);

        Reading([.. level.Length == 0 ? small : [], .. meta]).Should().Throw<UnreadableImageException>()
            .WithMessage("A HEIF box is smaller than its header.");
    }

    [Fact]
    public void LargestPixels_IspeCutShort_IsUnreadable()
        => ShouldDeclareNoSize(Heif(Box("ispe", Version, UInt32(30), [0, 0, 20])));

    [Fact]
    public void LargestPixels_BoxesNestedWithoutEnd_AreNotFollowed()
    {
        var nested = new byte[1_200_000];
        for (var at = 0; at < nested.Length; at += 12)
        {
            UInt32((uint)(nested.Length - at)).CopyTo(nested, at);
            "meta"u8.CopyTo(nested.AsSpan(at + 4));
        }

        ShouldDeclareNoSize(nested);
    }
}
