namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>A picture's file without the metadata its pixels do not need, which is all Magick gets of it.</summary>
/// <param name="File">The file.</param>
/// <param name="Orientation">The EXIF orientation the metadata gave; null when it gave none.</param>
/// <param name="ColourProfile">The profile to use when the file itself holds none; null when the metadata gave none.</param>
internal readonly record struct BarePicture(byte[] File, uint? Orientation = null, byte[]? ColourProfile = null)
{
    /// <summary>The file without some of its parts; the file itself when there are none.</summary>
    /// <param name="file">The whole file.</param>
    /// <param name="dropped">The parts, in the order they have in the file.</param>
    public static byte[] Without(byte[] file, IReadOnlyCollection<Range> dropped)
    {
        if (dropped.Count == 0)
            return file;

        var kept = new byte[file.Length - dropped.Sum(part => part.End.Value - part.Start.Value)];
        var rest = kept.AsSpan();
        var from = 0;
        foreach (var part in dropped)
        {
            file.AsSpan(from..part.Start.Value).CopyTo(rest);
            rest = rest[(part.Start.Value - from)..];
            from = part.End.Value;
        }

        file.AsSpan(from).CopyTo(rest);
        return kept;
    }
}
