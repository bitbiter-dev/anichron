using MetadataExtractor;
using MetadataExtractor.Formats.Avi;
using MetadataExtractor.Formats.QuickTime;
using System.Globalization;
using Directory = MetadataExtractor.Directory;

namespace Anichron.Worker.Ingestion.Extraction;

internal static class Durations
{
    public static int? Of(IReadOnlyList<Directory> directories)
        => OfMovieHeader(directories.OfType<QuickTimeMovieHeaderDirectory>().FirstOrDefault())
            ?? OfAviHeader(directories.OfType<AviDirectory>().FirstOrDefault());

    private static int? OfMovieHeader(QuickTimeMovieHeaderDirectory? movieHeader)
        => movieHeader?.GetObject(QuickTimeMovieHeaderDirectory.TagDuration) is TimeSpan duration && duration >= TimeSpan.Zero
           && movieHeader.TryGetInt64(QuickTimeMovieHeaderDirectory.TagTimeScale, out var unitsPerSecond)
           && IsKnown(duration, unitsPerSecond)
            ? (int)Math.Round(duration.TotalSeconds)
            : null;

    /// <summary>Whether a movie header's length is one: all ones say that it is unknown, and the reader finds no time
    /// scale in a 64-bit header, whose length it misreads.</summary>
    /// <param name="duration">The length as read.</param>
    /// <param name="unitsPerSecond">The header's time scale.</param>
    private static bool IsKnown(TimeSpan duration, long unitsPerSecond)
        => unitsPerSecond > 0 && Math.Round(duration.TotalSeconds * unitsPerSecond) < uint.MaxValue;

    private static int? OfAviHeader(AviDirectory? aviHeader)
        => aviHeader?.GetString(AviDirectory.TagDuration)?.Split(':') is [var hours, var minutes, var seconds]
           && TryParseWholeNumber(hours, out var h)
           && TryParseWholeNumber(minutes, out var m)
           && TryParseWholeNumber(seconds, out var s)
            ? (h * 3600) + (m * 60) + s
            : null;

    private static bool TryParseWholeNumber(string text, out int value)
        => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
