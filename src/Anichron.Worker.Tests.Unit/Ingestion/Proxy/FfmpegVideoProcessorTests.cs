using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using System.Text;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class FfmpegVideoProcessorTests
{
    private const string Bt709Probe = /*lang=json,strict*/ """
        {
            "programs": [],
            "streams": [
                { "color_space": "bt709", "color_transfer": "bt709", "color_primaries": "bt709" }
            ]
        }
        """;

    private const string Scale = "scale='if(gt(iw,ih),-2,trunc(min(720,iw)/2)*2)':'if(gt(iw,ih),trunc(min(720,ih)/2)*2,-2)'";

    private sealed class TestFixture
    {
        public IProcessLauncher Launcher { get; } = Substitute.For<IProcessLauncher>();

        public int VideoShortEdge { get; init; } = 720;

        public string ProbeOutput { get; init; } = Bt709Probe;

        public Func<string, bool> EncoderWorks { get; init; } = _ => true;

        public int TranscodeExitCode { get; init; }

        public int ProbeExitCode { get; init; }

        public List<string[]> EncoderProbes { get; } = [];

        public List<string[]> ColourProbes { get; } = [];

        public List<string[]> Transcodes { get; } = [];

        public FakeLogger<FfmpegVideoProcessor> Logger { get; } = new();

        public FfmpegVideoProcessor Build()
        {
            Launcher
                .RunAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
                .Returns(callInfo => Task.FromResult(Answer(callInfo.ArgAt<string>(0), [.. callInfo.ArgAt<IReadOnlyList<string>>(1)])));
            return new(
                Launcher,
                Options.Create(new WorkerSettings
                {
                    FfmpegPath = "/usr/bin/ffmpeg",
                    FfprobePath = "/usr/bin/ffprobe",
                    VideoShortEdge = VideoShortEdge,
                    VideoBitrateKbps = 4000,
                }),
                Logger);
        }

        private ProcessResult Answer(string fileName, string[] arguments)
        {
            if (fileName == "/usr/bin/ffprobe")
            {
                ColourProbes.Add(arguments);
                return new ProcessResult(ProbeExitCode, Encoding.UTF8.GetBytes(ProbeOutput), "probe failed\n");
            }

            if (arguments.Contains("/dev/null"))
            {
                EncoderProbes.Add(arguments);
                return new ProcessResult(EncoderWorks(arguments[Array.IndexOf(arguments, "-c:v") + 1]) ? 0 : 1, [], string.Empty);
            }

            Transcodes.Add(arguments);
            return new ProcessResult(TranscodeExitCode, [], "boom\n");
        }
    }

    private static string Probe(string transfer, string primaries, string matrix)
        => $$"""
            {
                "programs": [],
                "streams": [
                    { "color_space": "{{matrix}}", "color_transfer": "{{transfer}}", "color_primaries": "{{primaries}}" }
                ]
            }
            """;

    private static async Task<string> FilterForAsync(string probeOutput)
    {
        var fixture = new TestFixture { ProbeOutput = probeOutput };

        await fixture.Build().TranscodeAsync(new VideoInput("/src/video.mov", "mov"), "/out/video.mp4", CancellationToken.None);

        var transcode = fixture.Transcodes.Should().ContainSingle().Which;
        return transcode[Array.IndexOf(transcode, "-vf") + 1];
    }

    private static string EncoderOf(string[] arguments) => arguments[Array.IndexOf(arguments, "-c:v") + 1];

    // ==========================================================================
    // Encoder
    // ==========================================================================

    [Fact]
    public async Task TranscodeAsync_WhenFirstEncoderProbeSucceeds_UsesFirstEncoderForTranscodeAsync()
    {
        var fixture = new TestFixture();

        await fixture.Build().TranscodeAsync(new VideoInput("/src/video.mp4", "mov"), "/out/video.mp4", CancellationToken.None);

        EncoderOf(fixture.Transcodes.Should().ContainSingle().Which).Should().Be("h264_qsv");
    }

    [Fact]
    public async Task TranscodeAsync_WhenFirstEncoderProbeFails_TriesNextEncoderAsync()
    {
        var fixture = new TestFixture { EncoderWorks = encoder => encoder != "h264_qsv" };

        await fixture.Build().TranscodeAsync(new VideoInput("/src/video.mp4", "mov"), "/out/video.mp4", CancellationToken.None);

        fixture.EncoderProbes.Select(EncoderOf).Should().Equal("h264_qsv", "h264_nvenc");
        EncoderOf(fixture.Transcodes.Should().ContainSingle().Which).Should().Be("h264_nvenc");
    }

    [Fact]
    public async Task TranscodeAsync_WhenAllGpuEncodersFail_ProbesQuickSyncThenNvencThenFallsBackToLibx264Async()
    {
        var fixture = new TestFixture { EncoderWorks = _ => false };

        await fixture.Build().TranscodeAsync(new VideoInput("/src/video.mp4", "mov"), "/out/video.mp4", CancellationToken.None);

        fixture.EncoderProbes.Select(EncoderOf).Should().Equal("h264_qsv", "h264_nvenc", "libx264");
        EncoderOf(fixture.Transcodes.Should().ContainSingle().Which).Should().Be("libx264");
    }

    [Fact]
    public async Task TranscodeAsync_LogsTheCodecAndTheEncoderItSelectedAsync()
    {
        var fixture = new TestFixture { EncoderWorks = encoder => encoder != "h264_qsv" };

        await fixture.Build().TranscodeAsync(new VideoInput("/src/video.mp4", "mov"), "/out/video.mp4", CancellationToken.None);

        fixture.Logger.Collector.GetSnapshot().Select(r => r.Message).Should().Equal(
            "H.264 encoder h264_qsv is unavailable; trying next.",
            "Selected H.264 encoder: h264_nvenc.");
    }

    [Fact]
    public async Task TranscodeAsync_DetectedEncoderIsCached_DoesNotReprobeOnSubsequentCallsAsync()
    {
        var fixture = new TestFixture();
        var processor = fixture.Build();

        await processor.TranscodeAsync(new VideoInput("/src/video.mp4", "mov"), "/out/video.mp4", CancellationToken.None);
        var second = processor.TranscodeAsync(new VideoInput("/src/video2.mp4", "mov"), "/out/video2.mp4", CancellationToken.None);

        second.IsCompleted.Should().BeTrue("the first call released the encoder lock");
        await second;

        fixture.EncoderProbes.Should().ContainSingle();
        fixture.Transcodes.Should().HaveCount(2);
    }

    [Fact]
    public async Task TranscodeAsync_ProbesTheEncoderWithTheCodecsRealSettingsAsync()
    {
        var fixture = new TestFixture();

        await fixture.Build().TranscodeAsync(new VideoInput("/src/video.mp4", "mov"), "/out/video.mp4", CancellationToken.None);

        fixture.EncoderProbes.Should().ContainSingle().Which.Should().Equal(
            "-f", "lavfi",
            "-i", "color=black:s=64x64:r=1:d=0.1",
            "-c:v", "h264_qsv",
            "-pix_fmt", "yuv420p",
            "-profile:v", "high",
            "-level:v", "4.0",
            "-color_primaries", "bt709",
            "-color_trc", "bt709",
            "-colorspace", "bt709",
            "-a53cc", "0",
            "-f", "mp4",
            "/dev/null",
            "-y");
    }

    // ==========================================================================
    // Transcode
    // ==========================================================================

    [Fact]
    public async Task TranscodeAsync_Bt709Source_TranscodesToBt709TaggedMp4CappedOnTheShortEdgeAsync()
    {
        var fixture = new TestFixture();

        await fixture.Build().TranscodeAsync(new VideoInput("/data/originals/mira/clip.mov", "mov"), "/out/video.mp4.0123abcd.tmp", CancellationToken.None);

        fixture.Transcodes.Should().ContainSingle().Which.Should().Equal(
            "-hide_banner",
            "-loglevel", "error",
            "-f", "mov", "-protocol_whitelist", "file", "-i", "/data/originals/mira/clip.mov",
            "-map_metadata", "-1",
            "-map_chapters", "-1",
            "-sn", "-dn",
            "-vf", Scale,
            "-c:v", "h264_qsv",
            "-pix_fmt", "yuv420p",
            "-profile:v", "high",
            "-level:v", "4.0",
            "-color_primaries", "bt709",
            "-color_trc", "bt709",
            "-colorspace", "bt709",
            "-a53cc", "0",
            "-b:v", "4000k",
            "-c:a", "aac",
            "-b:a", "128k",
            "-movflags", "+faststart",
            "-f", "mp4",
            "-y",
            "/out/video.mp4.0123abcd.tmp");
    }

    [Fact]
    public async Task TranscodeAsync_AppliesTheShortEdgeFromOptionsAsync()
    {
        var fixture = new TestFixture { VideoShortEdge = 540 };

        await fixture.Build().TranscodeAsync(new VideoInput("/src/video.mp4", "mov"), "/out/video.mp4", CancellationToken.None);

        fixture.Transcodes.Should().ContainSingle().Which
            .Should().Contain("scale='if(gt(iw,ih),-2,trunc(min(540,iw)/2)*2)':'if(gt(iw,ih),trunc(min(540,ih)/2)*2,-2)'");
    }

    [Fact]
    public async Task TranscodeAsync_TranscodeFails_ExceptionStartsWithTheErrorThenTheSpaceJoinedCommandAsync()
    {
        var fixture = new TestFixture { TranscodeExitCode = 3 };

        var act = () => fixture.Build().TranscodeAsync(new VideoInput("/src/video.mp4", "mov"), "/out/video.mp4", CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<FfmpegException>()).Which;
        ex.ExitCode.Should().Be(3);
        ex.Stderr.Should().Be("boom\n");
        ex.Message.Should().StartWith("boom\nFFmpeg exited with code 3: /usr/bin/ffmpeg -hide_banner -loglevel error -f mov -protocol_whitelist file -i /src/video.mp4 -map_metadata ");
    }

    // ==========================================================================
    // Colour
    // ==========================================================================

    [Fact]
    public async Task TranscodeAsync_ReadsTheSourcesColourWithFfprobeAsync()
    {
        var fixture = new TestFixture();

        await fixture.Build().TranscodeAsync(new VideoInput("/data/originals/mira/clip.mov", "mov"), "/out/video.mp4", CancellationToken.None);

        fixture.ColourProbes.Should().ContainSingle().Which.Should().Equal(
            "-hide_banner", "-loglevel", "error",
            "-select_streams", "v:0",
            "-show_entries", "stream=color_transfer,color_primaries,color_space",
            "-of", "json",
            "-f", "mov", "-protocol_whitelist", "file", "-i", "/data/originals/mira/clip.mov");
    }

    [Fact]
    public async Task TranscodeAsync_FfprobeFails_ThrowsWithoutTranscodingAsync()
    {
        var fixture = new TestFixture { ProbeExitCode = 1 };

        var act = () => fixture.Build().TranscodeAsync(new VideoInput("/src/video.mp4", "mov"), "/out/video.mp4", CancellationToken.None);

        (await act.Should().ThrowAsync<FfmpegException>()).Which.Stderr.Should().Be("probe failed\n");
        fixture.Transcodes.Should().BeEmpty();
    }

    [Fact]
    public async Task TranscodeAsync_HlgSource_IsToneMappedToBt709Async()
    {
        var filter = await FilterForAsync(Probe("arib-std-b67", "bt2020", "bt2020nc"));

        filter.Should().Be(
            Scale
            + ",zscale=tin=arib-std-b67:pin=bt2020:min=bt2020nc:t=linear:npl=100,format=gbrpf32le,zscale=p=bt709"
            + ",setparams=colorspace=bt2020nc,tonemap=tonemap=mobius,zscale=t=bt709:m=bt709:r=tv,format=yuv420p");
    }

    [Fact]
    public async Task TranscodeAsync_PqSource_IsToneMappedToBt709Async()
    {
        var filter = await FilterForAsync(Probe("smpte2084", "bt2020", "bt2020nc"));

        filter.Should().Be(
            Scale
            + ",zscale=tin=smpte2084:pin=bt2020:min=bt2020nc:t=linear:npl=100,format=gbrpf32le,zscale=p=bt709"
            + ",setparams=colorspace=bt2020nc,tonemap=tonemap=mobius,zscale=t=bt709:m=bt709:r=tv,format=yuv420p");
    }

    [Fact]
    public async Task TranscodeAsync_HdrSourceWithoutPrimariesOrMatrix_IsTakenAsBt2020Async()
    {
        var filter = await FilterForAsync(Probe("arib-std-b67", "unknown", "unknown"));

        filter.Should().Contain("zscale=tin=arib-std-b67:pin=bt2020:min=bt2020nc:");
    }

    [Fact]
    public async Task TranscodeAsync_DisplayP3LivePhoto_IsConvertedToBt709WithoutAToneMapAsync()
    {
        var filter = await FilterForAsync(Probe("bt709", "smpte432", "smpte170m"));

        filter.Should().Be(
            Scale
            + ",zscale=tin=bt709:pin=smpte432:min=smpte170m:t=linear:npl=100,format=gbrpf32le,zscale=p=bt709"
            + ",zscale=t=bt709:m=bt709:r=tv,format=yuv420p");
    }

    [Fact]
    public async Task TranscodeAsync_SdrSourceWithoutTransferOrMatrix_IsTakenAsBt709Async()
    {
        var filter = await FilterForAsync(Probe("unknown", "smpte432", "unknown"));

        filter.Should().Contain("zscale=tin=bt709:pin=smpte432:min=bt709:");
    }

    [Theory]
    [InlineData("smpte170m")]
    [InlineData("smpte240m")]
    [InlineData("linear")]
    [InlineData("iec61966-2-1")]
    [InlineData("bt2020-10")]
    [InlineData("bt2020-12")]
    public async Task TranscodeAsync_OtherSdrTransfer_IsConvertedAsync(string transfer)
    {
        var filter = await FilterForAsync(Probe(transfer, "bt709", "bt709"));

        filter.Should().Contain($"zscale=tin={transfer}:pin=bt709:min=bt709:").And.NotContain("tonemap");
    }

    [Theory]
    [InlineData("bt470m")]
    [InlineData("bt470bg")]
    [InlineData("smpte170m")]
    [InlineData("smpte240m")]
    [InlineData("film")]
    [InlineData("bt2020")]
    [InlineData("smpte431")]
    [InlineData("smpte432")]
    public async Task TranscodeAsync_OtherPrimaries_AreConvertedAsync(string primaries)
    {
        var filter = await FilterForAsync(Probe("bt709", primaries, "bt709"));

        filter.Should().Contain($"zscale=tin=bt709:pin={primaries}:min=bt709:");
    }

    [Theory]
    [InlineData("fcc")]
    [InlineData("bt470bg")]
    [InlineData("smpte170m")]
    [InlineData("smpte240m")]
    [InlineData("bt2020nc")]
    public async Task TranscodeAsync_OtherMatrix_IsConvertedAsync(string matrix)
    {
        var filter = await FilterForAsync(Probe("bt709", "bt709", matrix));

        filter.Should().Contain($"zscale=tin=bt709:pin=bt709:min={matrix}:");
    }

    [Theory]
    [InlineData("unknown", "unknown", "unknown")]
    [InlineData("gamma22", "jedec-p22", "ycgco")]
    public async Task TranscodeAsync_UntaggedOrUnsupportedColour_IsLeftAsBt709Async(string transfer, string primaries, string matrix)
    {
        var filter = await FilterForAsync(Probe(transfer, primaries, matrix));

        filter.Should().Be(Scale);
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{ "programs": [], "streams": [] }""")]
    [InlineData(/*lang=json,strict*/ """{ "programs": [], "streams": [ {} ] }""")]
    public async Task TranscodeAsync_NoColourReported_IsLeftAsBt709Async(string probeOutput)
    {
        var filter = await FilterForAsync(probeOutput);

        filter.Should().Be(Scale);
    }

    // ==========================================================================
    // FfmpegException
    // ==========================================================================

    [Fact]
    public void FfmpegException_FourParamCtor_SetsExitCode()
    {
        var ex = new FfmpegException("ffmpeg", "-i source.mp4", 1, "error output");

        ex.ExitCode.Should().Be(1);
    }

    [Fact]
    public void FfmpegException_FourParamCtor_SetsStderr()
    {
        var ex = new FfmpegException("ffmpeg", "-i source.mp4", 1, "error output");

        ex.Stderr.Should().Be("error output");
    }

    [Fact]
    public void FfmpegException_FourParamCtor_MessageContainsExitCodeAndArgs()
    {
        var ex = new FfmpegException("ffmpeg", "-i source.mp4", 2, "some error");

        ex.Message.Should().Contain("2").And.Contain("-i source.mp4");
    }

    [Fact]
    public void FfmpegException_FourParamCtor_MessageStartsWithTheTrimmedError()
    {
        var ex = new FfmpegException("ffmpeg", "-i source.mp4", 1, " \nUnable to choose an output format\n");

        ex.Message.Should().Be("Unable to choose an output format\nFFmpeg exited with code 1: ffmpeg -i source.mp4");
    }

    [Fact]
    public void FfmpegException_FourParamCtor_WithoutStderr_MessageIsTheCommand()
    {
        var ex = new FfmpegException("ffmpeg", "-i source.mp4", 1, " \n");

        ex.Message.Should().Be("FFmpeg exited with code 1: ffmpeg -i source.mp4");
    }

    [Fact]
    public void FfmpegException_ParameterlessCtor_HasEmptyStderr()
    {
        new FfmpegException().Stderr.Should().BeEmpty();
    }

    // ==========================================================================
    // Dispose
    // ==========================================================================

    [Fact]
    public void Dispose_DoesNotThrow()
    {
        var processor = new TestFixture().Build();

        var act = processor.Dispose;

        act.Should().NotThrow();
    }
}
