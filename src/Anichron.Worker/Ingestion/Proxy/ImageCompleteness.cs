using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

internal static class ImageCompleteness
{
    private const byte markerPrefix = 0xFF;
    private const byte endOfImage = 0xD9;
    private const int pngSignatureLength = 8;
    private const uint pngChunkFraming = 12;
    private const byte gifTrailer = 0x3B;

    public static void EnsureHeif(ReadOnlySpan<byte> heif)
    {
        while (!heif.IsEmpty)
        {
            if (!BinaryPrimitives.TryReadUInt32BigEndian(heif, out var compactSize))
                throw HeifEndsEarly();

            var size = compactSize == 1 ? LargeSize(heif) : compactSize;
            if (size == 0)
                return;
            if (size > (ulong)heif.Length)
                throw HeifEndsEarly();

            heif = heif[(int)size..];
        }
    }

    private static ulong LargeSize(ReadOnlySpan<byte> box)
        => box.Length >= 16 ? BinaryPrimitives.ReadUInt64BigEndian(box[8..]) : throw HeifEndsEarly();

    public static void EnsureJpeg(ReadOnlySpan<byte> jpeg)
    {
        var rest = jpeg[2..];
        while (true)
        {
            var prefix = rest.IndexOf(markerPrefix);
            if (prefix < 0)
                throw JpegEndsEarly();

            rest = rest[(prefix + 1)..];
            var code = rest.IndexOfAnyExcept(markerPrefix);
            if (code < 0)
                throw JpegEndsEarly();

            var marker = rest[code];
            rest = rest[(code + 1)..];
            if (marker == endOfImage)
                return;
            if (marker is 0x00 or 0x01 or (>= 0xD0 and <= 0xD7))
                continue;

            rest = rest[Math.Min(SegmentLength(rest), rest.Length)..];
        }
    }

    private static ushort SegmentLength(ReadOnlySpan<byte> segment)
        => BinaryPrimitives.TryReadUInt16BigEndian(segment, out var length) ? length : (ushort)0;

    public static void EnsureWebp(ReadOnlySpan<byte> webp)
    {
        var size = BinaryPrimitives.ReadUInt32LittleEndian(webp[4..]);
        if ((ulong)size + 8 > (ulong)webp.Length)
            throw WebpEndsEarly();
    }

    public static void EnsurePng(ReadOnlySpan<byte> png)
    {
        var rest = png[pngSignatureLength..];
        while (BinaryPrimitives.TryReadUInt32BigEndian(rest, out var length)
               && (ulong)length + pngChunkFraming <= (ulong)rest.Length)
        {
            if (rest[4..8].SequenceEqual("IEND"u8))
                return;
            rest = rest[(int)(length + pngChunkFraming)..];
        }

        throw PngEndsEarly();
    }

    public static void EnsureGif(ReadOnlySpan<byte> gif)
    {
        if (gif[^1] != gifTrailer)
            throw GifEndsEarly();
    }

    public static void EnsureBmp(ReadOnlySpan<byte> bmp)
    {
        if (!BinaryPrimitives.TryReadUInt32LittleEndian(bmp[2..], out var size) || size > (ulong)bmp.Length)
            throw BmpEndsEarly();
    }

    private static IncompleteImageException HeifEndsEarly()
        => new("The image data is incomplete: the file ends inside a HEIF box.");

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
}
