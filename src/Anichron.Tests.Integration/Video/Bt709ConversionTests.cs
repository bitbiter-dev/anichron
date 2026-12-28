using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using ImageMagick;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Anichron.Tests.Integration.Video;

public sealed class Bt709ConversionTests(WorkerImage image) : IClassFixture<WorkerImage>
{
    private const int Tolerance = 8;

    private static readonly IOptions<WorkerSettings> Settings = Options.Create(new WorkerSettings());

    public static TheoryData<string, string, int, int> Patches => new()
    {
        { WorkerImage.HlgPatches, "5a4a3a", 80, 45 },
        { WorkerImage.HlgPatches, "404040", 240, 45 },
        { WorkerImage.HlgPatches, "bfbfbf", 80, 135 },
        { WorkerImage.P3Patches, "b04030", 80, 45 },
        { WorkerImage.P3Patches, "a0a040", 240, 45 },
        { WorkerImage.P3Patches, "c06040", 80, 135 },
        { WorkerImage.PqPatches, "7a6a50", 240, 45 },
        { WorkerImage.PqPatches, "808080", 80, 135 },
        { WorkerImage.PqPatches, "906850", 240, 135 },
    };

    [Theory]
    [MemberData(nameof(Patches))]
    public async Task WebVideo_OfATaggedClip_IsBt709WithTheReferenceColoursAsync(string clip, string patch, int x, int y)
    {
        var ct = TestContext.Current.CancellationToken;
        var proxy = Path.Combine(image.WorkDirectory, $"video-{clip}-{patch}.mp4");
        using var processor = new FfmpegVideoProcessor(image.Launcher, Settings, NullLogger<FfmpegVideoProcessor>.Instance);

        await processor.TranscodeAsync(new VideoInput(image.PathOf(clip), "mov"), proxy, ct);

        var stream = await ProbeAsync(proxy, ct);
        stream.GetProperty("pix_fmt").GetString().Should().Be("yuv420p");
        stream.GetProperty("color_primaries").GetString().Should().Be("bt709");
        stream.GetProperty("color_transfer").GetString().Should().Be("bt709");
        stream.GetProperty("color_space").GetString().Should().Be("bt709");
        using var frame = await DecodeAsBt709Async(proxy, ct);
        Average(frame, x, y).Should().BeEquivalentTo(Reference(clip, patch), o => o.Using<int>(c => c.Subject.Should().BeCloseTo(c.Expectation, Tolerance)).WhenTypeIs<int>());
    }

    [Theory]
    [MemberData(nameof(Patches))]
    public async Task Poster_OfATaggedClip_HasTheReferenceColoursAsync(string clip, string patch, int x, int y)
    {
        var ct = TestContext.Current.CancellationToken;

        using var poster = await new FfmpegFrameExtractor(image.Launcher, new MagickImageDecoder(new PictureMemory(Settings)), Settings)
            .ExtractAsync(new VideoInput(image.PathOf(clip), "mov"), ct);

        Average(poster.Pixels, x, y).Should().BeEquivalentTo(Reference(clip, patch), o => o.Using<int>(c => c.Subject.Should().BeCloseTo(c.Expectation, Tolerance)).WhenTypeIs<int>());
    }

    private async Task<JsonElement> ProbeAsync(string path, CancellationToken ct)
    {
        var output = await image.Launcher.RunFfmpegQuietlyAsync(
            "ffprobe",
            ["-select_streams", "v:0", "-show_entries", "stream=pix_fmt,color_primaries,color_transfer,color_space", "-of", "json", path],
            ct);
        using var json = JsonDocument.Parse(output);
        return json.RootElement.GetProperty("streams")[0].Clone();
    }

    private async Task<MagickImage> DecodeAsBt709Async(string path, CancellationToken ct)
    {
        var png = await image.Launcher.RunFfmpegQuietlyAsync(
            "ffmpeg",
            ["-ss", "1", "-i", path, "-frames:v", "1", "-vf", "scale=in_color_matrix=bt709:in_range=tv,format=rgb24", "-c:v", "png", "-f", "image2pipe", "-"],
            ct);
        return new MagickImage(png, MagickFormat.Png);
    }

    private static int[] Average(MagickImage frame, int x, int y)
    {
        using var pixels = frame.GetPixels();
        long r = 0, g = 0, b = 0;
        for (var row = y - 10; row < y + 10; row++)
        {
            for (var column = x - 10; column < x + 10; column++)
            {
                var pixel = pixels.GetPixel(column, row).ToColor()!;
                r += pixel.R;
                g += pixel.G;
                b += pixel.B;
            }
        }

        return [(int)(r / 400), (int)(g / 400), (int)(b / 400)];
    }

    private static int[] Reference(string clip, string patch)
    {
        double[] signal = [.. Enumerable.Range(0, 3).Select(i => Convert.ToInt32(patch.Substring(i * 2, 2), 16) / 255.0)];
        return clip switch
        {
            WorkerImage.HlgPatches => ToneMapped(Bt2020ToBt709(HlgDisplay(signal))),
            WorkerImage.PqPatches => ToneMapped(Bt2020ToBt709([.. signal.Select(e => PqEotf(e) / 100)])),
            _ => Encoded(P3ToBt709([.. signal.Select(e => Math.Pow(e, 2.4))])),
        };
    }

    // BT.2100 HLG at 1000 cd/m², 100 cd/m² SDR white.
    private static double[] HlgDisplay(double[] signal)
    {
        double[] scene = [.. signal.Select(InverseHlgOetf)];
        var luminance = (0.2627 * scene[0]) + (0.6780 * scene[1]) + (0.0593 * scene[2]);
        return [.. scene.Select(e => 1000 * Math.Pow(luminance, 0.2) * e / 100)];
    }

    // BT.2087.
    private static double[] Bt2020ToBt709(double[] linear) => Multiply(
        [
            [1.6605, -0.5876, -0.0728],
            [-0.1246, 1.1329, -0.0083],
            [-0.0182, -0.1006, 1.1187],
        ],
        linear);

    // Display P3 (D65) to BT.709.
    private static double[] P3ToBt709(double[] linear) => Multiply(
        [
            [1.2249, -0.2249, 0.0],
            [-0.0421, 1.0421, 0.0],
            [-0.0196, -0.0786, 1.0983],
        ],
        linear);

    private static double[] Multiply(double[][] matrix, double[] vector)
        => [.. matrix.Select(row => row.Zip(vector, (m, v) => m * v).Sum())];

    // Möbius on the brightest channel, peak 10.
    private static int[] ToneMapped(double[] linear)
    {
        var brightest = linear.Max();
        var scale = Mobius(brightest, knee: 0.3, peak: 10) / brightest;
        return Encoded([.. linear.Select(v => v * scale)]);
    }

    // BT.1886.
    private static int[] Encoded(double[] linear)
        => [.. linear.Select(v => (int)Math.Round(255 * Math.Pow(Math.Clamp(v, 0, 1), 1 / 2.4)))];

    private static double Mobius(double value, double knee, double peak)
    {
        if (value <= knee)
            return value;
        var a = -knee * knee * (peak - 1) / ((knee * knee) - (2 * knee) + peak);
        var b = ((knee * knee) - (2 * knee * peak) + peak) / (peak - 1);
        return ((b * b) + (2 * b * knee) + (knee * knee)) / (b - a) * (value + a) / (value + b);
    }

    private static double InverseHlgOetf(double signal)
    {
        const double a = 0.17883277, b = 0.28466892, c = 0.55991073;
        return signal <= 0.5 ? signal * signal / 3 : (Math.Exp((signal - c) / a) + b) / 12;
    }

    // SMPTE ST 2084, in cd/m².
    private static double PqEotf(double signal)
    {
        const double m1 = 0.1593017578125, m2 = 78.84375, c1 = 0.8359375, c2 = 18.8515625, c3 = 18.6875;
        var power = Math.Pow(signal, 1 / m2);
        return 10000 * Math.Pow(Math.Max(power - c1, 0) / (c2 - (c3 * power)), 1 / m1);
    }
}
