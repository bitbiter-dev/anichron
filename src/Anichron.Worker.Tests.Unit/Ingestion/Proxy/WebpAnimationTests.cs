using Anichron.Worker.Ingestion.Proxy;
using ImageMagick;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class WebpAnimationTests
{
    private const string Animated = "56503858 0A000000 02000000 070000 070000 ";
    private const string Still = "56503858 0A000000 3C000000 070000 070000 ";
    private const string Loop = "414E494D 06000000 FFFFFFFF0000 ";
    private const string Exif = "45584946 03000000 4D4D00 00 ";
    private const string Area = "000000 000000 070000 070000 640000 00 ";
    private const string Alpha = "414C5048 02000000 A1A2 ";
    private const string Lossy = "56503820 04000000 B1B2B3B4 ";
    private const string Lossless = "5650384C 03000000 C1C2C3 00 ";
    private const string Unknown = "58585858 02000000 D1D2 ";

    private static byte[] Riff(string chunks)
    {
        var body = Hex(chunks);
        return [.. "RIFF"u8, .. BitConverter.GetBytes(body.Length + 4), .. "WEBP"u8, .. body];
    }

    private static string Frame(string chunks)
    {
        var length = Hex(Area + chunks).Length;
        return $"414E4D46 {Convert.ToHexString(BitConverter.GetBytes(length))} {Area}{chunks}";
    }

    private static string FirstFrame(byte[] webp) => Convert.ToHexString(WebpAnimation.FirstFrame(webp));

    private static string Expected(string chunks) => Convert.ToHexString(Riff(chunks));

    [Theory]
    [InlineData(Lossy)]
    [InlineData(Alpha + Lossy)]
    [InlineData(Lossless)]
    public void FirstFrame_SeveralFrames_KeepsTheFirstAndEveryChunkThatIsNoFrame(string bitstream)
        => FirstFrame(Riff(Animated + Loop + Frame(bitstream) + Frame(Lossy) + Frame(Lossless) + Exif))
            .Should().Be(Expected(Animated + Loop + Frame(bitstream) + Exif));

    [Fact]
    public void FirstFrame_FramesInsideTheFirst_AreDropped()
        => FirstFrame(Riff(Animated + Loop + Frame(Lossy + Frame(Lossy) + Frame(Lossy))))
            .Should().Be(Expected(Animated + Loop + Frame(Lossy)));

    [Fact]
    public void FirstFrame_FramesInsideTheFirstBeforeItsBitstream_AreDropped()
        => FirstFrame(Riff(Animated + Loop + Frame(Frame(Lossless) + Unknown + Alpha + Lossy)))
            .Should().Be(Expected(Animated + Loop + Frame(Alpha + Lossy)));

    [Fact]
    public void FirstFrame_SecondBitstreamInTheFirstFrame_IsDropped()
        => FirstFrame(Riff(Animated + Loop + Frame(Lossless + Lossy)))
            .Should().Be(Expected(Animated + Loop + Frame(Lossless)));

    [Fact]
    public void FirstFrame_BytesAfterTheRiffSize_AreDropped()
        => FirstFrame([.. Riff(Animated + Loop + Frame(Lossy)), .. Hex(Exif)])
            .Should().Be(Expected(Animated + Loop + Frame(Lossy)));

    [Theory]
    [InlineData(Exif + "414E4D46 10000000 " + Area)]
    [InlineData("414E4D46 10000000 " + Area + "58585858 00000000")]
    public void FirstFrame_ChunksEndingWhereTheirHeaderSays_AreKept(string chunks)
        => FirstFrame(Riff(Animated + Loop + chunks)).Should().Be(Expected(Animated + Loop + chunks));

    [Fact]
    public void FirstFrame_LastChunkWithoutItsPadding_IsKeptPadded()
        => FirstFrame(Riff(Animated + Loop + Frame(Lossy) + "45584946 03000000 4D4D00"))
            .Should().Be(Expected(Animated + Loop + Frame(Lossy) + Exif));

    [Theory]
    [InlineData("414E4D46 FFFFFFFF 0000")]
    [InlineData("45584946 03000000 4D4D")]
    [InlineData("414E4D46 000000")]
    public void FirstFrame_ChunkEndingAfterTheFile_EndsTheAnimation(string cut)
        => FirstFrame(Riff(Animated + Loop + Frame(Lossy) + cut))
            .Should().Be(Expected(Animated + Loop + Frame(Lossy)));

    [Theory]
    [InlineData("414E4D46 00000000")]
    [InlineData("414E4D46 0F000000 000000 000000 070000 070000 640000 00")]
    public void FirstFrame_FirstFrameSmallerThanItsHeader_IsUnreadable(string frame)
    {
        var act = () => WebpAnimation.FirstFrame(Riff(Animated + Loop + frame + Frame(Lossy)));

        act.Should().Throw<UnreadableImageException>().WithMessage("The WebP's first frame ends before its own header does.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    public void FirstFrame_RiffSizeThatHoldsNoChunk_IsTheEmptyFile(byte size)
    {
        var webp = Riff(Animated + Loop + Frame(Lossy));
        webp.AsSpan(4, 4).Clear();
        webp[4] = size;

        FirstFrame(webp).Should().Be(Expected(""));
    }

    [Theory]
    [InlineData(Still + Lossy + Exif)]
    [InlineData(Lossy)]
    [InlineData("56503858")]
    [InlineData("56503858 0A000000")]
    [InlineData("")]
    [InlineData("58585858 0A000000 02000000 070000 070000")]
    public void FirstFrame_StillPicture_IsTheFileItself(string chunks)
    {
        var webp = Riff(chunks);

        WebpAnimation.FirstFrame(webp).Should().BeSameAs(webp);
    }

    [Fact]
    public void FirstFrame_FileOfADecodedAnimation_HoldsOneFrame()
    {
        using var frames = new MagickImageCollection
        {
            new MagickImage(MagickColors.Red, 8, 8) { AnimationDelay = 10 },
            new MagickImage(MagickColors.Blue, 8, 8) { AnimationDelay = 10 },
        };
        var webp = frames.ToByteArray(MagickFormat.WebP);
        Encoding.ASCII.GetString(webp).Should().Contain("ANMF");

        using var kept = new MagickImageCollection(WebpAnimation.FirstFrame(webp), MagickFormat.WebP);

        kept.Should().ContainSingle();
    }
}
