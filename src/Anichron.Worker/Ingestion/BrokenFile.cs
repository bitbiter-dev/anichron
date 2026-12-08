using Anichron.Worker.Ingestion.Proxy;

namespace Anichron.Worker.Ingestion;

internal static class BrokenFile
{
    internal static bool Rejected(Exception exception)
        => exception is IncompleteImageException
            or UnreadableImageException
            or MetadataExtractor.ImageProcessingException
            or FfmpegException;
}
