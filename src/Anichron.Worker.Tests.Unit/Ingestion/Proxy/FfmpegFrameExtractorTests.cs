using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Anichron.Worker.Tests.Unit.TestDoubles;
using ImageMagick;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class FfmpegFrameExtractorTests
{
    private static readonly string[] FrameAtOneSecond =
    [
        "-hide_banner", "-loglevel", "error",
        "-ss", "1",
        "-f", "mov", "-protocol_whitelist", "file", "-i", "/data/originals/mira/clip.mov",
        "-frames:v", "1", "-pix_fmt", "rgb24", "-c:v", "png", "-f", "image2pipe", "-",
    ];

    private static readonly string[] FirstFrame =
    [
        "-hide_banner", "-loglevel", "error",
        "-f", "mov", "-protocol_whitelist", "file", "-i", "/data/originals/mira/clip.mov",
        "-frames:v", "1", "-pix_fmt", "rgb24", "-c:v", "png", "-f", "image2pipe", "-",
    ];

    private static readonly string[] ColourProbe =
    [
        "-hide_banner", "-loglevel", "error",
        "-select_streams", "v:0",
        "-show_entries", "stream=color_transfer,color_primaries,color_space",
        "-of", "json",
        "-f", "mov", "-protocol_whitelist", "file", "-i", "/data/originals/mira/clip.mov",
    ];

    private readonly IProcessLauncher launcher = Substitute.For<IProcessLauncher>();

    public FfmpegFrameExtractorTests() => ProbeAnswers("bt709", "bt709", "bt709");

    private FfmpegFrameExtractor Build()
        => new(launcher, PictureMemories.Decoder(), Options.Create(new WorkerSettings { FfmpegPath = "/usr/bin/ffmpeg", FfprobePath = "/usr/bin/ffprobe" }));

    private void ProbeAnswers(string transfer, string primaries, string matrix)
        => launcher.RunAsync("/usr/bin/ffprobe", Arg.Is<IReadOnlyList<string>>(a => a.SequenceEqual(ColourProbe)), Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(
                0,
                System.Text.Encoding.UTF8.GetBytes(
                    $$"""{ "streams": [ { "color_transfer": "{{transfer}}", "color_primaries": "{{primaries}}", "color_space": "{{matrix}}" } ] }"""),
                string.Empty));

    private static string[] WithFilter(string[] arguments, string filter)
    {
        var input = Array.IndexOf(arguments, "-frames:v");
        return [.. arguments[..input], "-vf", filter, .. arguments[input..]];
    }

    private static byte[] Png(int width, int height)
    {
        using var image = new MagickImage(MagickColors.Black, (uint)width, (uint)height);
        return image.ToByteArray(MagickFormat.Png);
    }

    private void Answer(string[] arguments, ProcessResult result)
        => launcher.RunAsync("/usr/bin/ffmpeg", Arg.Is<IReadOnlyList<string>>(a => a.SequenceEqual(arguments)), Arg.Any<CancellationToken>())
            .Returns(result);

    [Fact]
    public async Task ExtractAsync_VideoLongerThanASecond_ReturnsItsFrameAtOneSecondAsync()
    {
        Answer(FrameAtOneSecond, new ProcessResult(0, Png(6, 4), string.Empty));

        using var frame = await Build().ExtractAsync(new VideoInput("/data/originals/mira/clip.mov", "mov"), TestContext.Current.CancellationToken);

        frame.Size.Should().Be(new PixelSize(6, 4));
        await launcher.Received(1).RunAsync("/usr/bin/ffmpeg", Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExtractAsync_ClipShorterThanASecond_ReturnsItsFirstFrameAsync()
    {
        Answer(FrameAtOneSecond, new ProcessResult(0, [], string.Empty));
        Answer(FirstFrame, new ProcessResult(0, Png(3, 5), string.Empty));

        using var frame = await Build().ExtractAsync(new VideoInput("/data/originals/mira/clip.mov", "mov"), TestContext.Current.CancellationToken);

        frame.Size.Should().Be(new PixelSize(3, 5));
    }

    [Fact]
    public async Task ExtractAsync_FfmpegFails_ThrowsWithItsErrorWithoutRetryingAsync()
    {
        Answer(FrameAtOneSecond, new ProcessResult(1, [], "moov atom not found\n"));

        var act = () => Build().ExtractAsync(new VideoInput("/data/originals/mira/clip.mov", "mov"), TestContext.Current.CancellationToken);

        var thrown = await act.Should().ThrowAsync<FfmpegException>();
        thrown.Which.ExitCode.Should().Be(1);
        thrown.Which.Stderr.Should().Be("moov atom not found\n");
        thrown.Which.Message.Should().Be(
            "moov atom not found\n"
            + "FFmpeg exited with code 1: /usr/bin/ffmpeg -hide_banner -loglevel error -ss 1 -f mov -protocol_whitelist file -i /data/originals/mira/clip.mov "
            + "-frames:v 1 -pix_fmt rgb24 -c:v png -f image2pipe -");
        await launcher.Received(1).RunAsync("/usr/bin/ffmpeg", Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExtractAsync_FirstFrameFails_ThrowsWithItsErrorAsync()
    {
        Answer(FrameAtOneSecond, new ProcessResult(0, [], string.Empty));
        Answer(FirstFrame, new ProcessResult(234, [], "Invalid data\n"));

        var act = () => Build().ExtractAsync(new VideoInput("/data/originals/mira/clip.mov", "mov"), TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<FfmpegException>()).Which.ExitCode.Should().Be(234);
    }

    [Fact]
    public async Task ExtractAsync_NoFrameAtAll_ThrowsNamingTheVideoAsync()
    {
        Answer(FrameAtOneSecond, new ProcessResult(0, [], string.Empty));
        Answer(FirstFrame, new ProcessResult(0, [], string.Empty));

        var act = () => Build().ExtractAsync(new VideoInput("/data/originals/mira/clip.mov", "mov"), TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<FfmpegException>().WithMessage("FFmpeg read no frame from /data/originals/mira/clip.mov.");
    }

    [Fact]
    public async Task ExtractAsync_HlgVideo_ToneMapsBothFramesToBt709OnceProbedAsync()
    {
        ProbeAnswers("arib-std-b67", "bt2020", "bt2020nc");
        const string toBt709 = "zscale=tin=arib-std-b67:pin=bt2020:min=bt2020nc:t=linear:npl=100,format=gbrpf32le,zscale=p=bt709"
            + ",setparams=colorspace=bt2020nc,tonemap=tonemap=mobius,zscale=t=bt709,format=gbrp";
        Answer(WithFilter(FrameAtOneSecond, toBt709), new ProcessResult(0, [], string.Empty));
        Answer(WithFilter(FirstFrame, toBt709), new ProcessResult(0, Png(3, 5), string.Empty));

        using var frame = await Build().ExtractAsync(new VideoInput("/data/originals/mira/clip.mov", "mov"), TestContext.Current.CancellationToken);

        frame.Size.Should().Be(new PixelSize(3, 5));
        await launcher.Received(1).RunAsync("/usr/bin/ffprobe", Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExtractAsync_DisplayP3Video_ConvertsItsFrameToBt709WithoutAToneMapAsync()
    {
        ProbeAnswers("bt709", "smpte432", "smpte170m");
        Answer(
            WithFilter(
                FrameAtOneSecond,
                "zscale=tin=bt709:pin=smpte432:min=smpte170m:t=linear:npl=100,format=gbrpf32le,zscale=p=bt709,zscale=t=bt709,format=gbrp"),
            new ProcessResult(0, Png(6, 4), string.Empty));

        using var frame = await Build().ExtractAsync(new VideoInput("/data/originals/mira/clip.mov", "mov"), TestContext.Current.CancellationToken);

        frame.Size.Should().Be(new PixelSize(6, 4));
    }
}
