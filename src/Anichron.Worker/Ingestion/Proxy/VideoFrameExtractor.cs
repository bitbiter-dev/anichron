using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Ingestion.Proxy;

internal interface IVideoFrameExtractor
{
    Task<UprightImage> ExtractAsync(VideoInput source, CancellationToken ct);
}

internal sealed class FfmpegFrameExtractor(
    IProcessLauncher processLauncher,
    IUprightImageDecoder decoder,
    IOptions<WorkerSettings> options) : IVideoFrameExtractor
{
    private const string bt709Output = "zscale=t=bt709,format=gbrp";

    public async Task<UprightImage> ExtractAsync(VideoInput source, CancellationToken ct)
    {
        var colour = await processLauncher.ProbeColourAsync(options.Value.FfprobePath, source, ct);
        string[] filter = colour.Bt709Filter(bt709Output) is { } bt709 ? ["-vf", bt709] : [];
        var frame = await ReadFrameAsync(["-ss", "1", .. source.Arguments, .. filter], ct);
        if (frame.Length == 0)
            frame = await ReadFrameAsync([.. source.Arguments, .. filter], ct);
        if (frame.Length == 0)
            throw new FfmpegException($"FFmpeg read no frame from {source.Path}.");
        return await decoder.DecodeAsync(frame, [], ct);
    }

    private Task<byte[]> ReadFrameAsync(string[] input, CancellationToken ct)
        => processLauncher.RunFfmpegQuietlyAsync(
            options.Value.FfmpegPath,
            [.. input, "-frames:v", "1", "-pix_fmt", "rgb24", "-c:v", "png", "-f", "image2pipe", "-"],
            ct);
}
