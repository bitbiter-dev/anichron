using Anichron.Worker.Files;
using Anichron.Worker.Ingestion;

namespace Anichron.Worker.Crawling;

internal static class FileFingerprint
{
    public const string Unread = "-";

    public static string Of(OriginalFile file) => $"{file.Length}:{file.LastWriteTimeUtc.Ticks}";

    public static string Of(IngestionItem item, IReadOnlyDictionary<string, string> files)
        => item.SecondaryFile is { } secondary
            ? $"{files[item.AbsolutePath]}|{files[secondary.AbsolutePath]}"
            : files[item.AbsolutePath];
}
