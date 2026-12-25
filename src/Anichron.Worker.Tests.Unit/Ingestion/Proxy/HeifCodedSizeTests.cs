using Anichron.Worker.Ingestion.Proxy;
using System.Buffers.Binary;
using System.Text;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class HeifCodedSizeTests
{
    private static byte[] Box(string type, params byte[][] content)
    {
        byte[] body = [.. content.SelectMany(part => part)];
        return [.. BigEndian((uint)(8 + body.Length)), .. Encoding.ASCII.GetBytes(type), .. body];
    }

    private static byte[] LargeBox(string type, ulong size, byte[] body)
    {
        var length = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(length, size);
        return [0, 0, 0, 1, .. Encoding.ASCII.GetBytes(type), .. length, .. body];
    }

    private static byte[] BigEndian(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] Version => [0, 0, 0, 0];

    private static byte[] Ispe(uint width, uint height) => Box("ispe", Version, BigEndian(width), BigEndian(height));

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
        BigEndian(0).CopyTo(meta, 0);

        HeifCodedSize.LargestPixels(meta).Should().Be(600);
    }

    [Theory]
    [InlineData("")]
    [InlineData("00000008")]
    [InlineData("000000016D657461")]
    [InlineData("0000000166726565000000000000000F")]
    [InlineData("0000000766726565")]
    [InlineData("000000096D657461")]
    [InlineData("000000086D657461")]
    [InlineData("0000000A6D6574610000")]
    [InlineData("0000000C6D65746100000000")]
    public void LargestPixels_BrokenBoxes_IsZero(string hex)
        => HeifCodedSize.LargestPixels(Convert.FromHexString(hex)).Should().Be(0);

    [Fact]
    public void LargestPixels_BrokenBoxAfterAnImage_KeepsTheImage()
        => HeifCodedSize.LargestPixels([.. Heif(Ispe(30, 20)), .. BigEndian(500), .. "free"u8]).Should().Be(600);

    [Fact]
    public void LargestPixels_IspeCutShort_IsZero()
        => HeifCodedSize.LargestPixels(Heif(Box("ispe", Version, BigEndian(30), [0, 0, 20]))).Should().Be(0);

    [Fact]
    public void LargestPixels_BoxesNestedWithoutEnd_AreNotFollowed()
    {
        var nested = new byte[1_200_000];
        for (var at = 0; at < nested.Length; at += 12)
        {
            BigEndian((uint)(nested.Length - at)).CopyTo(nested, at);
            "meta"u8.CopyTo(nested.AsSpan(at + 4));
        }

        HeifCodedSize.LargestPixels(nested).Should().Be(0);
    }
}
