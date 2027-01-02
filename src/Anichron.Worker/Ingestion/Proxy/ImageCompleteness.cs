using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

internal static class ImageCompleteness
{
    /// <summary>
    /// The most pixels a file's JPEG scans may go through: twice the ten scans encoders write by default, at the whole pixel budget.
    /// Also the most bytes that may go into a TIFF's strips or tiles, which is more than an array can hold of a file, or come out of its tiles.
    /// </summary>
    internal const ulong ScanBudget = 20 * MagickImageDecoder.PixelBudget;

    public static void EnsureHeif(ReadOnlySpan<byte> heif)
    {
        var more = true;
        while (more)
            more = IsoBox.TryTake(ref heif, out _, out _);
    }

    /// <summary>Checks the scans too, because the decoder goes through the whole picture for each.</summary>
    /// <param name="jpeg">The whole file.</param>
    /// <exception cref="IncompleteImageException">The file ends before the picture does.</exception>
    /// <exception cref="UnreadableImageException">The scans take more than <see cref="ScanBudget"/>.</exception>
    public static void EnsureJpeg(ReadOnlySpan<byte> jpeg)
    {
        var scans = JpegScans.Of(jpeg);
        if (!scans.IsWhole)
            throw JpegEndsEarly();
        if (scans.Pixels > ScanBudget)
            throw new UnreadableImageException($"The JPEG has {scans.Count} scans of {scans.ScanPixels} pixels, more than the {ScanBudget} the Worker decodes.");
    }

    public static void EnsureWebp(ReadOnlySpan<byte> webp)
    {
        if (WebpChunk.DeclaredLength(webp) > (ulong)webp.Length)
            throw WebpEndsEarly();
    }

    public static void EnsurePng(ReadOnlySpan<byte> png)
    {
        var rest = png[PngChunk.SignatureLength..];
        while (PngChunk.TryTake(ref rest, out var type, out _))
        {
            if (type.SequenceEqual("IEND"u8))
                return;
        }

        throw PngEndsEarly();
    }

    public static void EnsureGif(ReadOnlySpan<byte> gif)
    {
        var at = GifBlock.First(gif);
        while (at < gif.Length)
        {
            if (gif[at] == GifBlock.Trailer)
                return;
            at = GifBlock.After(gif, at);
        }

        throw GifEndsEarly();
    }

    public static void EnsureBmp(ReadOnlySpan<byte> bmp)
    {
        if (!BinaryPrimitives.TryReadUInt32LittleEndian(bmp[2..], out var size) || size > (ulong)bmp.Length)
            throw BmpEndsEarly();
    }

    /// <summary>
    /// Checks where the tiles end, not the strips: a strip that is cut short makes libtiff fail, a tile only comes out black.
    /// Checks how much there is to go through in both, because strips or tiles can share their bytes and a tile can be far larger than the picture.
    /// </summary>
    /// <param name="tiff">The whole file.</param>
    /// <exception cref="IncompleteImageException">A tile's data ends after the file does.</exception>
    /// <exception cref="UnreadableImageException">The strips or tiles take more than <see cref="ScanBudget"/>, or JPEGs in them overlap.</exception>
    public static void EnsureTiff(ReadOnlySpan<byte> tiff)
    {
        if (TiffDirectory.TilesEnd(tiff) > (ulong)tiff.Length)
            throw TiffEndsEarly();

        var work = TiffWork.Of(tiff).Total;
        if (work > ScanBudget)
            throw new UnreadableImageException($"Decoding the TIFF goes through {work} pixels or bytes, more than the {ScanBudget} the Worker decodes.");
    }

    private static IncompleteImageException JpegEndsEarly()
        => new("The image data is incomplete: the file ends before the JPEG's end-of-image marker.");

    private static IncompleteImageException WebpEndsEarly()
        => new("The image data is incomplete: the file ends before the size its RIFF header gives.");

    private static IncompleteImageException PngEndsEarly()
        => new("The image data is incomplete: the file ends before the PNG's IEND chunk.");

    private static IncompleteImageException GifEndsEarly()
        => new("The image data is incomplete: the file ends before the GIF's trailer.");

    private static IncompleteImageException BmpEndsEarly()
        => new("The image data is incomplete: the file ends before the size its BMP header gives.");

    private static IncompleteImageException TiffEndsEarly()
        => new("The image data is incomplete: the file ends before a tile of the TIFF does.");
}
