using Anichron.Worker.Files;
using Anichron.Worker.Ingestion;

namespace Anichron.Worker.Crawling;

/// <summary>An item the walk found, with its files' size and modified time as the walk read them.</summary>
/// <param name="Item">The item.</param>
/// <param name="Fingerprint">Its files' fingerprints, the video's after the photo's.</param>
internal sealed record ListedItem(IngestionItem Item, string Fingerprint);

internal static class FileFingerprint
{
    public const string Unread = "-";

    public static string Of(OriginalFile file) => $"{file.Length}:{file.LastWriteTimeUtc.Ticks}";

    public static string Of(IngestionItem item, IReadOnlyDictionary<string, string> files)
        => item.SecondaryFile is { } secondary
            ? $"{files[item.AbsolutePath]}|{files[secondary.AbsolutePath]}"
            : files[item.AbsolutePath];
}
