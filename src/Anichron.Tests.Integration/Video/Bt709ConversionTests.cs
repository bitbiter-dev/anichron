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

    public static TheoryData<string, int, int> Patches => new()
    {
        { "5a4a3a", 80, 45 },
        { "404040", 240, 45 },
        { "bfbfbf", 80, 135 },
    };

    private string Source => image.HlgPatches;

    [Theory]
    [MemberData(nameof(Patches))]
    public async Task WebVideo_OfAnHlgClip_IsBt709WithTheReferenceColoursAsync(string patch, int x, int y)
    {
        var ct = TestContext.Current.CancellationToken;
        var proxy = Path.Combine(image.WorkDirectory, $"video-{patch}.mp4");
        using var processor = new FfmpegVideoProcessor(image.Launcher, Settings, NullLogger<FfmpegVideoProcessor>.Instance);

        await processor.TranscodeAsync(Source, proxy, ct);

        var stream = await ProbeAsync(proxy, ct);
        stream.GetProperty("pix_fmt").GetString().Should().Be("yuv420p");
        stream.GetProperty("color_primaries").GetString().Should().Be("bt709");
        stream.GetProperty("color_transfer").GetString().Should().Be("bt709");
        stream.GetProperty("color_space").GetString().Should().Be("bt709");
        using var frame = await DecodeAsBt709Async(proxy, ct);
        Average(frame, x, y).Should().BeEquivalentTo(Reference(patch), o => o.Using<int>(c => c.Subject.Should().BeCloseTo(c.Expectation, Tolerance)).WhenTypeIs<int>());
    }

    [Theory]
    [MemberData(nameof(Patches))]
    public async Task Poster_OfAnHlgClip_HasTheReferenceColoursAsync(string patch, int x, int y)
    {
        var ct = TestContext.Current.CancellationToken;

        using var poster = await new FfmpegFrameExtractor(image.Launcher, new MagickImageDecoder(), Settings).ExtractAsync(Source, ct);

        Average(poster.Pixels, x, y).Should().BeEquivalentTo(Reference(patch), o => o.Using<int>(c => c.Subject.Should().BeCloseTo(c.Expectation, Tolerance)).WhenTypeIs<int>());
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

    // BT.2100 HLG at 1000 cd/m², 100 cd/m² SDR white, BT.2087 matrix, Möbius tone map, BT.1886.
    private static int[] Reference(string patch)
    {
        double[] signal = [.. Enumerable.Range(0, 3).Select(i => Convert.ToInt32(patch.Substring(i * 2, 2), 16) / 255.0)];
        double[] scene = [.. signal.Select(InverseHlgOetf)];
        var luminance = (0.2627 * scene[0]) + (0.6780 * scene[1]) + (0.0593 * scene[2]);
        double[] display = [.. scene.Select(e => 1000 * Math.Pow(luminance, 0.2) * e / 100)];
        double[][] toBt709 =
        [
            [1.6605, -0.5876, -0.0728],
            [-0.1246, 1.1329, -0.0083],
            [-0.0182, -0.1006, 1.1187],
        ];
        double[] linear = [.. toBt709.Select(row => row.Zip(display, (m, v) => m * v).Sum())];
        var brightest = linear.Max();
        var scale = Mobius(brightest, knee: 0.3, peak: 10) / brightest;
        return [.. linear.Select(v => (int)Math.Round(255 * Math.Pow(Math.Clamp(v * scale, 0, 1), 1 / 2.4)))];
    }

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
}
