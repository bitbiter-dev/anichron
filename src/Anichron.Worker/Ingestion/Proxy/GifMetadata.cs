namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Takes the extensions out that a GIF has before its first picture, up to those its look needs.</summary>
internal static class GifMetadata
{
    private const int flagsOffset = 10;
    private const int headerLength = 13;
    private const byte extension = 0x21;
    private const byte graphicControl = 0xF9;
    private const byte application = 0xFF;
    private const byte picture = 0x2C;

    /// <summary>The file as Magick gets it.</summary>
    /// <param name="gif">The whole file.</param>
    /// <remarks>Magick reads no further than the first picture, and takes no orientation from a GIF's XMP.</remarks>
    public static BarePicture Strip(byte[] gif)
    {
        List<Range> dropped = [];
        var at = headerLength + ColourTableLength(gif);
        while (at < gif.Length && gif[at] != picture)
        {
            var start = at++;
            if (gif[start] != extension)
                continue;

            at = AfterBlocks(gif, start + 2);
            if (!ShapesThePicture(gif.AsSpan(start..at)))
                dropped.Add(start..at);
        }

        return new(BarePicture.Without(gif, dropped));
    }

    private static int ColourTableLength(byte[] gif)
        => gif.Length > flagsOffset && (gif[flagsOffset] & 0x80) != 0 ? 3 * (2 << (gif[flagsOffset] & 0x07)) : 0;

    private static int AfterBlocks(byte[] gif, int at)
    {
        while (at < gif.Length && gif[at] != 0)
            at += gif[at] + 1;
        return Math.Min(at + 1, gif.Length);
    }

    private static bool ShapesThePicture(ReadOnlySpan<byte> block)
        => block is [_, graphicControl, ..]
           || (block is [_, application, 11, ..] && (block[3..].StartsWith("ICCRGBG1012"u8) || block[3..].StartsWith("ImageMagick"u8)));
}
