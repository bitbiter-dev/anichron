using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using ImageMagick;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Text;
using System.Text.Json;

namespace Anichron.Tests.Integration.Video;

public sealed class ProxyMetadataTests(WorkerImage image) : IClassFixture<WorkerImage>
{
    private const string Location = "+47.3769+008.5417/";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WebVideo_OfAClipWithMetadata_CarriesNoneOfItAsync()
    {
        var source = await TaggedClipAsync();
        var before = await ProbeAsync(source);
        before.GetProperty("format").GetProperty("tags").GetProperty("location").GetString().Should().Be(Location);
        before.GetProperty("format").GetProperty("tags").GetProperty("title").GetString().Should().Be("A secret title");
        before.GetProperty("chapters").GetArrayLength().Should().Be(1);
        StreamTypes(before).Should().Contain(["subtitle", "data"]);

        var proxy = await TranscodeAsync(source, "tagged-proxy.mp4");

        var after = await ProbeAsync(proxy);
        StreamTypes(after).Should().Equal("video", "audio");
        after.GetProperty("chapters").GetArrayLength().Should().Be(0);
        after.GetProperty("format").GetProperty("tags").EnumerateObject().Select(tag => tag.Name)
            .Should().BeEquivalentTo("major_brand", "minor_version", "compatible_brands", "encoder");
        Encoding.Latin1.GetString(await File.ReadAllBytesAsync(proxy, Ct)).Should().NotContain("secret").And.NotContain("47.37");
    }

    [Fact]
    public async Task WebVideo_OfARotatedClip_PlaysUprightAsync()
    {
        var stored = image.PathOf("stored.mov");
        await FfmpegAsync(
            "-f", "lavfi", "-i", "color=black:s=320x180:r=10:d=1,drawbox=w=160:h=90:color=white:t=fill",
            "-c:v", "libx264", "-pix_fmt", "yuv420p", "-y", stored);
        var rotated = image.PathOf("rotated.mov");
        await FfmpegAsync("-display_rotation:v:0", "270", "-i", stored, "-c", "copy", "-y", rotated);
        (await ProbeAsync(rotated)).GetProperty("streams")[0].GetProperty("side_data_list")[0]
            .GetProperty("rotation").GetInt32().Should().Be(-90);

        var proxy = await TranscodeAsync(rotated, "rotated-proxy.mp4");

        var stream = (await ProbeAsync(proxy)).GetProperty("streams")[0];
        stream.TryGetProperty("side_data_list", out _).Should().BeFalse();
        using var frame = new MagickImage(
            await image.Launcher.RunFfmpegQuietlyAsync(
                "ffmpeg", ["-i", proxy, "-frames:v", "1", "-c:v", "png", "-f", "image2pipe", "-"], Ct),
            MagickFormat.Png);
        (frame.Width, frame.Height).Should().Be((180u, 320u));
        using var pixels = frame.GetPixels();
        pixels.GetPixel(135, 80).ToColor()!.R.Should().BeGreaterThan(200);
        pixels.GetPixel(45, 80).ToColor()!.R.Should().BeLessThan(50);
        pixels.GetPixel(135, 240).ToColor()!.R.Should().BeLessThan(50);
    }

    [Fact]
    public async Task WebVideo_OfAClipWithClosedCaptionsInItsPicture_CarriesNoneAsync()
    {
        var plain = image.PathOf("plain.h264");
        await FfmpegAsync("-f", "lavfi", "-i", "testsrc=s=320x180:r=10:d=1", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-f", "h264", "-y", plain);
        var captioned = image.PathOf("captioned.h264");
        await File.WriteAllBytesAsync(captioned, WithCaptions(await File.ReadAllBytesAsync(plain, Ct)), Ct);
        var clip = image.PathOf("captioned.mov");
        await FfmpegAsync("-r", "10", "-f", "h264", "-i", captioned, "-c", "copy", "-y", clip);
        (await FrameSideDataAsync(clip)).Should().Contain("Closed Captions");

        var proxy = await TranscodeAsync(clip, "captioned-proxy.mp4");

        (await FrameSideDataAsync(proxy)).Should().Contain("frames").And.NotContain("Closed Captions");
    }

    // An ATSC A/53 caption message before every coded picture.
    private static byte[] WithCaptions(byte[] h264)
    {
        var message = Convert.FromHexString("0000000106040EB500314741393403C1FFFC9420FF80");
        var result = new List<byte>();
        for (var at = 0; at < h264.Length; at++)
        {
            if (at + 3 < h264.Length && h264.AsSpan(at, 3).SequenceEqual((byte[])[0, 0, 1]) && (h264[at + 3] & 0x1F) is 1 or 5)
                result.AddRange(message);
            result.Add(h264[at]);
        }

        return [.. result];
    }

    private async Task<string> FrameSideDataAsync(string path)
        => Encoding.UTF8.GetString(await image.Launcher.RunFfmpegQuietlyAsync(
            "ffprobe", ["-select_streams", "v:0", "-show_frames", "-of", "json", path], Ct));

    private async Task<string> TaggedClipAsync()
    {
        await File.WriteAllTextAsync(
            image.PathOf("tags.txt"),
            $"""
            ;FFMETADATA1
            title=A secret title
            location={Location}
            [CHAPTER]
            TIMEBASE=1/1000
            START=0
            END=1000
            title=A secret chapter

            """,
            Ct);
        await File.WriteAllTextAsync(image.PathOf("words.srt"), "1\n00:00:00,000 --> 00:00:01,000\nA secret subtitle\n", Ct);
        var clip = image.PathOf("tagged.mov");
        await FfmpegAsync(
            "-f", "lavfi", "-i", "testsrc=s=320x180:r=10:d=2",
            "-f", "lavfi", "-i", "sine=d=2",
            "-i", image.PathOf("words.srt"),
            "-f", "ffmetadata", "-i", image.PathOf("tags.txt"),
            "-map", "0", "-map", "1", "-map", "2", "-map_metadata", "3", "-map_chapters", "3",
            "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", "-c:s", "mov_text",
            "-metadata:s:v", "handler_name=A secret handler", "-timecode", "01:02:03:04",
            "-y", clip);
        return clip;
    }

    private Task<byte[]> FfmpegAsync(params string[] arguments) => image.Launcher.RunFfmpegQuietlyAsync("ffmpeg", arguments, Ct);

    private async Task<string> TranscodeAsync(string source, string name)
    {
        var proxy = image.PathOf(name);
        using var processor = new FfmpegVideoProcessor(
            image.Launcher, Options.Create(new WorkerSettings()), NullLogger<FfmpegVideoProcessor>.Instance);
        await processor.TranscodeAsync(new VideoInput(source, "mov"), proxy, Ct);
        return proxy;
    }

    private async Task<JsonElement> ProbeAsync(string path)
    {
        var output = await image.Launcher.RunFfmpegQuietlyAsync(
            "ffprobe", ["-show_format", "-show_streams", "-show_chapters", "-of", "json", path], Ct);
        using var json = JsonDocument.Parse(output);
        return json.RootElement.Clone();
    }

    private static IEnumerable<string?> StreamTypes(JsonElement probe)
        => probe.GetProperty("streams").EnumerateArray().Select(stream => stream.GetProperty("codec_type").GetString());
}
