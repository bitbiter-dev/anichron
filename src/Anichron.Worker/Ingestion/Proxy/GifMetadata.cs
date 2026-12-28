namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Takes the extensions out that a GIF has before its first picture, up to those its look needs.</summary>
internal static class GifMetadata
{
    private const byte graphicControl = 0xF9;
    private const byte application = 0xFF;

    /// <summary>The file as Magick gets it.</summary>
    /// <param name="gif">The whole file.</param>
    /// <remarks>Magick reads no further than the first picture, and takes no orientation from a GIF's XMP.</remarks>
    public static BarePicture Strip(byte[] gif)
    {
        List<Range> dropped = [];
        var at = GifBlock.First(gif);
        while (at < gif.Length && gif[at] != GifBlock.Picture)
        {
            var start = at++;
            if (gif[start] != GifBlock.Extension)
                continue;

            at = GifBlock.AfterExtension(gif, start);
            if (!ShapesThePicture(gif.AsSpan(start..at)))
                dropped.Add(start..at);
        }

        return new(BarePicture.Without(gif, dropped));
    }

    private static bool ShapesThePicture(ReadOnlySpan<byte> block)
        => block is [_, graphicControl, ..]
           || (block is [_, application, 11, ..] && (block[3..].StartsWith("ICCRGBG1012"u8) || block[3..].StartsWith("ImageMagick"u8)));
}
