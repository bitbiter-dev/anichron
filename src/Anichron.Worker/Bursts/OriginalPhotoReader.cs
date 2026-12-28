using Anichron.Core.Domain;
using Anichron.Worker.Files;
using Anichron.Worker.Ingestion.Extraction;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif.Makernotes;

namespace Anichron.Worker.Bursts;

/// <summary>What burst detection reads from a photo's original.</summary>
/// <param name="CameraBurstId">Apple's BurstUUID, or null when the camera wrote none.</param>
internal sealed record OriginalPhotoFacts(string? CameraBurstId)
{
    internal static OriginalPhotoFacts Unknown { get; } = new(CameraBurstId: null);
}

internal interface IOriginalPhotoReader
{
    /// <summary>Reads the original once; an unreadable or refused one is logged and yields no facts.</summary>
    /// <param name="rootPath">The storage config's root.</param>
    /// <param name="relativePath">The original's path under the root.</param>
    OriginalPhotoFacts Read(string rootPath, string relativePath);
}

internal sealed partial class OriginalPhotoReader(IOriginalFiles originals, ILogger<OriginalPhotoReader> logger)
    : IOriginalPhotoReader
{
    public OriginalPhotoFacts Read(string rootPath, string relativePath)
    {
        try
        {
            using var original = originals.Open(rootPath, relativePath);
            if (original is null)
            {
                Log.Refused(logger, OriginalPath.Of(rootPath, relativePath));
                return OriginalPhotoFacts.Unknown;
            }

            using var stream = original.OpenRead();
            return Describe(MediaMetadata.Read(stream, MediaType.Image));
        }
        catch (Exception ex)
        {
            Log.Unreadable(logger, OriginalPath.Of(rootPath, relativePath), ex);
            return OriginalPhotoFacts.Unknown;
        }
    }

    internal static OriginalPhotoFacts Describe(IReadOnlyList<MetadataExtractor.Directory> directories)
    {
        var burstId = directories.OfType<AppleMakernoteDirectory>().FirstOrDefault()?.GetString(AppleMakernoteDirectory.TagBurstUuid);
        return new(string.IsNullOrWhiteSpace(burstId) ? null : burstId);
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read {Path} for burst detection; it is grouped by similarity alone.")]
        public static partial void Unreadable(ILogger logger, string path, Exception exception);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping {Path} for burst detection: it is a link, sits behind one, or is not a regular file.")]
        public static partial void Refused(ILogger logger, string path);
    }
}
