using Anichron.Worker.Ingestion.Proxy;
using System.Text;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class IsoBoxTests
{
    private static byte[] Hex(string hex) => Convert.FromHexString(hex.Replace(" ", "", StringComparison.Ordinal));

    private static string Walk(string hex)
    {
        ReadOnlySpan<byte> boxes = Hex(hex);
        var walked = new List<string>();
        while (IsoBox.TryTake(ref boxes, out var type, out var content))
            walked.Add($"{Encoding.ASCII.GetString(type)}={Convert.ToHexString(content)}");
        walked.Add($"left={Convert.ToHexString(boxes)}");
        return string.Join(' ', walked);
    }

    [Theory]
    [InlineData("", "left=")]
    [InlineData("00000008 66726565", "free= left=")]
    [InlineData("0000000A 66726565 0102 00000008 6D657461", "free=0102 meta= left=")]
    [InlineData("00000001 6D646174 0000000000000010", "mdat= left=")]
    [InlineData("00000001 6D646174 0000000000000012 0102 00000008 66726565", "mdat=0102 free= left=")]
    [InlineData("00000000 6D646174 0102030405", "mdat=0102030405 left=")]
    [InlineData("00000000 6D646174", "mdat= left=")]
    public void TryTake_WholeBoxes_AreTakenToTheEnd(string hex, string walked) => Walk(hex).Should().Be(walked);

    [Theory]
    [InlineData("00000008 66726565 00000000", "free= left=00000000")]
    [InlineData("00000000 FFFFFF", "left=00000000FFFFFF")]
    public void TryTake_ZeroSizeWithNoRoomForAType_EndsTheBoxes(string hex, string walked) => Walk(hex).Should().Be(walked);

    [Theory]
    [InlineData("00")]
    [InlineData("000000")]
    [InlineData("00000008")]
    [InlineData("00000009 66726565")]
    [InlineData("00000008 66726565 0000000A")]
    [InlineData("00000001")]
    [InlineData("00000001 66")]
    [InlineData("00000001 66726565")]
    [InlineData("00000001 66726565 00000000000000")]
    [InlineData("00000001 66726565 0000000000000011")]
    [InlineData("00000001 66726565 FFFFFFFFFFFFFFFF")]
    public void TryTake_BoxEndingAfterTheBoxes_IsIncomplete(string hex)
    {
        var act = () => Walk(hex);

        act.Should().Throw<IncompleteImageException>()
            .WithMessage("The image data is incomplete: a HEIF box ends after the file or the box that holds it.");
    }

    [Theory]
    [InlineData("00000002 66726565")]
    [InlineData("00000007 66726565 00")]
    [InlineData("00000007 667265")]
    [InlineData("00000004")]
    [InlineData("00000001 66726565 000000000000000F")]
    [InlineData("00000001 66726565 0000000000000000")]
    public void TryTake_BoxSmallerThanItsHeader_IsUnreadable(string hex)
    {
        var act = () => Walk(hex);

        act.Should().Throw<UnreadableImageException>().WithMessage("A HEIF box is smaller than its header.");
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("010203", "")]
    [InlineData("01020304", "")]
    [InlineData("0102030405", "05")]
    public void AfterVersion_Content_IsWhatFollowsTheFourBytes(string content, string after)
        => Convert.ToHexString(IsoBox.AfterVersion(Hex(content))).Should().Be(after);
}
