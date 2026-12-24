using Anichron.Core.Domain;
using Anichron.Worker.Files;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Settings;
using MetadataExtractor;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Admits an item's files to its work item's <see cref="ProxySpace"/> at what their proxies are expected to
/// take.</summary>
/// <param name="options">The video proxy's bitrate.</param>
internal sealed class ProxyAdmission(IOptions<WorkerSettings> options)
{
    private const long bitsPerByte = 8;
    private const long bitsPerKilobit = 1000;

    /// <summary>Admits the item's primary file: a photo at nothing, a video at its estimate.</summary>
    /// <param name="context">The item, its metadata extracted.</param>
    /// <exception cref="WaitingForSpaceException">The proxies do not fit.</exception>
    public void AdmitPrimary(IngestionContext context)
    {
        var bytes = context.Item.PrimaryMediaType == MediaType.Video
            ? VideoBytes(context.Extracted?.Description.DurationInSeconds, context.Original)
            : 0;
        context.Space.Admit(context.AttemptId, ProxyPart.Primary, bytes);
    }

    /// <summary>Admits the item's Live Photo video at its estimate.</summary>
    /// <param name="context">The item, which holds a video.</param>
    /// <exception cref="WaitingForSpaceException">The proxies do not fit.</exception>
    public void AdmitVideo(IngestionContext context)
    {
        var video = context.Secondary!.Original;
        context.Space.Admit(context.AttemptId, ProxyPart.Video, VideoBytes(DurationOf(video), video));
    }

    private long VideoBytes(int? seconds, OriginalFile original)
        => seconds is { } length
            ? (long)length * (options.Value.VideoBitrateKbps + FfmpegVideoProcessor.AudioBitrateKbps) * bitsPerKilobit / bitsPerByte
            : original.Length;

    private static int? DurationOf(OriginalFile video)
    {
        try
        {
            using var stream = video.OpenRead();
            return Durations.Of(ImageMetadataReader.ReadMetadata(stream));
        }
        catch (Exception ex) when (BrokenFile.Rejected(ex))
        // Stryker disable once Block
        {
            return null;
        }
    }
}
