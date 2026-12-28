namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Takes the extensions out that a GIF has before its first picture, up to those its look needs.</summary>
internal static class GifMetadata
{
    private const byte graphicControl = 0xF9;

    /// <summary>The file as Magick gets it.</summary>
    /// <param name="gif">The whole file.</param>
    /// <remarks>
    /// Magick reads no further than the first picture, and takes no orientation from a GIF's XMP.
    /// Of several colour profiles, the last one holds.
    /// </remarks>
    public static BarePicture Strip(byte[] gif)
    {
        List<Range> dropped = [];
        (int DroppedBefore, Range Block)? profile = null;
        var at = GifBlock.First(gif);
        while (at < gif.Length && gif[at] != GifBlock.Picture)
        {
            var start = at++;
            if (gif[start] != GifBlock.Extension)
                continue;

            at = GifBlock.AfterExtension(gif, start);
            var block = gif.AsSpan(start..at);
            if (GifBlock.IsOf(block, "ICCRGBG1012"u8))
            {
                if (profile is { } earlier)
                    dropped.Insert(earlier.DroppedBefore, earlier.Block);
                profile = (dropped.Count, start..at);
            }
            else if (!ShapesThePicture(block))
            {
                dropped.Add(start..at);
            }
        }

        return new(BarePicture.Without(gif, dropped));
    }

    private static bool ShapesThePicture(ReadOnlySpan<byte> block)
        => block is [_, graphicControl, ..] || GifBlock.IsOf(block, "ImageMagick"u8);
}
