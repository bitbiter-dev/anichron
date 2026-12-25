using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Ingestion.Proxy;

internal interface IVideoProcessor
{
    Task TranscodeAsync(VideoInput source, string outputPath, CancellationToken ct);
}

internal sealed partial class FfmpegVideoProcessor(
    IProcessLauncher processLauncher,
    IOptions<WorkerSettings> options,
    ILogger<FfmpegVideoProcessor> logger) : IVideoProcessor, IDisposable
{
    /// <summary>The audio bitrate of a video proxy.</summary>
    internal const int AudioBitrateKbps = 128;

    private readonly VideoCodec codec = VideoCodec.H264;
    private readonly SemaphoreSlim encoderDetectionLock = new(1, 1);
    private string? detectedEncoder;

    public async Task TranscodeAsync(VideoInput source, string outputPath, CancellationToken ct)
    {
        string encoder;
        await encoderDetectionLock.WaitAsync(ct);
        try
        {
            detectedEncoder ??= await DetectEncoderAsync(ct);
            encoder = detectedEncoder;
        }
        finally
        {
            encoderDetectionLock.Release();
        }

        var colour = await processLauncher.ProbeColourAsync(options.Value.FfprobePath, source, ct);
        await RunFfmpegAsync(source, outputPath, encoder, colour, ct);
    }

    private async Task<string> DetectEncoderAsync(CancellationToken ct)
    {
        foreach (var encoder in codec.Encoders)
        {
            if (await ProbeEncoderAsync(encoder, ct))
            {
                Log.EncoderSelected(logger, codec.Name, encoder);
                return encoder;
            }

            if (encoder != codec.SoftwareEncoder)
                Log.EncoderUnavailable(logger, codec.Name, encoder);
        }

        return codec.SoftwareEncoder;
    }

    private async Task<bool> ProbeEncoderAsync(string encoder, CancellationToken ct)
    {
        // /dev/null is Linux-only; the deployment target is linux/amd64 + linux/arm64 (see Dockerfile).
        string[] arguments =
        [
            "-f", "lavfi",
            "-i", "color=black:s=64x64:r=1:d=0.1",
            .. codec.EncodeArguments(encoder),
            "-f", "mp4",
            "/dev/null",
            "-y",
        ];
        var result = await processLauncher.RunAsync(options.Value.FfmpegPath, arguments, ct);
        return result.ExitCode == 0;
    }

    private async Task RunFfmpegAsync(VideoInput source, string outputPath, string encoder, VideoColour colour, CancellationToken ct)
    {
        var shortEdge = options.Value.VideoShortEdge;
        var scale = $"scale='if(gt(iw,ih),-2,trunc(min({shortEdge},iw)/2)*2)':'if(gt(iw,ih),trunc(min({shortEdge},ih)/2)*2,-2)'";
        var bt709 = colour.Bt709Filter(codec.Bt709Output);
        string[] arguments =
        [
            .. source.Arguments,
            "-map_metadata", "-1",
            "-map_chapters", "-1",
            "-sn", "-dn",
            "-vf", bt709 is null ? scale : $"{scale},{bt709}",
            .. codec.EncodeArguments(encoder),
            "-b:v", $"{options.Value.VideoBitrateKbps}k",
            "-c:a", "aac",
            "-b:a", $"{AudioBitrateKbps}k",
            "-movflags", "+faststart",
            "-f", "mp4",
            "-y",
            outputPath,
        ];
        await processLauncher.RunFfmpegQuietlyAsync(options.Value.FfmpegPath, arguments, ct);
    }

    public void Dispose() => encoderDetectionLock.Dispose();

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Information, Message = "Selected {Codec} encoder: {Encoder}.")]
        public static partial void EncoderSelected(ILogger logger, string codec, string encoder);

        [LoggerMessage(Level = LogLevel.Debug, Message = "{Codec} encoder {Encoder} is unavailable; trying next.")]
        public static partial void EncoderUnavailable(ILogger logger, string codec, string encoder);
    }
}
