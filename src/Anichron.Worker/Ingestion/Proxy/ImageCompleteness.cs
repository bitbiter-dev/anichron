using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

internal static class ImageCompleteness
{
    private const byte markerPrefix = 0xFF;
    private const byte endOfImage = 0xD9;
    private const int gifFlagsOffset = 10;
    private const int gifHeaderLength = 13;
    private const int gifImageLength = 10;
    private const byte gifExtension = 0x21;
    private const byte gifImage = 0x2C;
    private const byte gifTrailer = 0x3B;

    public static void EnsureHeif(ReadOnlySpan<byte> heif)
    {
        var more = true;
        while (more)
            more = IsoBox.TryTake(ref heif, out _, out _);
    }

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
        var rest = AfterColourTable(gif, gifFlagsOffset, gifHeaderLength);
        while (!rest.IsEmpty)
        {
            switch (rest[0])
            {
                case gifTrailer:
                    return;
                case gifExtension:
                    rest = AfterSubBlocks(From(rest, 2));
                    break;
                case gifImage:
                    rest = AfterSubBlocks(From(AfterColourTable(rest, gifImageLength - 1, gifImageLength), 1));
                    break;
                default:
                    rest = rest[1..];
                    break;
            }
        }

        throw GifEndsEarly();
    }

    /// <summary>What follows a GIF's header or image descriptor and the colour table its flags announce.</summary>
    /// <param name="block">The header or descriptor and all after it.</param>
    /// <param name="flags">Where its flags are.</param>
    /// <param name="length">Its length without the table.</param>
    private static ReadOnlySpan<byte> AfterColourTable(ReadOnlySpan<byte> block, int flags, int length)
    {
        var table = flags < block.Length && (block[flags] & 0x80) != 0 ? 3 * (2 << (block[flags] & 0x07)) : 0;
        return From(block, length + table);
    }

    private static ReadOnlySpan<byte> AfterSubBlocks(ReadOnlySpan<byte> blocks)
    {
        while (blocks is [not 0, ..])
            blocks = From(blocks, blocks[0] + 1);
        return From(blocks, 1);
    }

    private static ReadOnlySpan<byte> From(ReadOnlySpan<byte> bytes, int offset) => bytes[Math.Min(offset, bytes.Length)..];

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
