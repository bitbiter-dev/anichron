using MetadataExtractor.Formats.Avi;
using MetadataExtractor.Formats.QuickTime;
using Directory = MetadataExtractor.Directory;

namespace Anichron.Worker.Ingestion.Extraction;

internal static class Durations
{
    public static int? Of(IReadOnlyList<Directory> directories)
        => directories.Select(LengthIn).FirstOrDefault(seconds => seconds is not null);

    /// <summary>Sets a video's length, unless it is none: a header without a rate gives no finite one.</summary>
    /// <param name="directory">Takes the length.</param>
    /// <param name="tag">The length's tag.</param>
    /// <param name="seconds">The length as the header's numbers give it.</param>
    public static void Set(Directory directory, int tag, double seconds)
    {
        if (seconds <= int.MaxValue)
            directory.Set(tag, TimeSpan.FromSeconds(seconds));
    }

    private static int? LengthIn(Directory directory) => directory switch
    {
        QuickTimeMovieHeaderDirectory => WholeSeconds(directory, QuickTimeMovieHeaderDirectory.TagDuration),
        AviDirectory => WholeSeconds(directory, AviDirectory.TagDuration),
        _ => null,
    };

    private static int? WholeSeconds(Directory directory, int tag)
        => directory.GetObject(tag) is TimeSpan duration ? (int)Math.Round(duration.TotalSeconds) : null;
}
