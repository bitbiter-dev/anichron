using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

internal static class ImageCompleteness
{
    /// <summary>The most pixels a JPEG's scans may go through: twice the ten scans encoders write by default, at the whole pixel budget.</summary>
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
        var rest = jpeg[JpegSegment.SignatureLength..];
        var scans = 0ul;
        var pixels = 0ul;
        while (JpegSegment.TryTake(ref rest, out var marker, out _, out var body))
        {
            if (marker == JpegSegment.EndOfImage)
            {
                EnsureWithinScanBudget(scans, pixels);
                return;
            }

            pixels = Math.Max(pixels, JpegSegment.FramePixels(marker, body));
            if (marker == JpegSegment.StartOfScan)
                scans++;
        }

        throw JpegEndsEarly();
    }

    private static void EnsureWithinScanBudget(ulong scans, ulong pixels)
    {
        if (scans * pixels > ScanBudget)
            throw new UnreadableImageException($"The JPEG has {scans} scans of {pixels} pixels, more than the {ScanBudget} the Worker decodes.");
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

    /// <summary>Checks the tiles only: a strip that is cut short makes libtiff fail, a tile only comes out black.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <exception cref="IncompleteImageException">A tile's data ends after the file does.</exception>
    public static void EnsureTiff(ReadOnlySpan<byte> tiff)
    {
        if (TiffDirectory.TilesEnd(tiff) > (ulong)tiff.Length)
            throw TiffEndsEarly();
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
