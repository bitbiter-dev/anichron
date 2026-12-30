namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>What decoding a TIFF's strips or tiles goes through.</summary>
/// <param name="Total">
/// The bytes gone through in every strip or tile, those that share their bytes included; for a JPEG the pixels decoded when they are more,
/// and for tiles the bytes that come out of them when those are more.
/// </param>
/// <param name="LargestFrame">The pixels of the largest JPEG, which libjpeg can hold whole however small its strip is.</param>
/// <param name="CoefficientBytes">The most libjpeg holds of one JPEG beside its pixels (<see cref="JpegScans.CoefficientBytes"/>).</param>
internal readonly record struct TiffWork(UInt128 Total, ulong LargestFrame = 0, ulong CoefficientBytes = 0)
{
    private const ulong oldStyleJpeg = 6;
    private const ulong jpeg = 7;

    /// <summary>The samples libtiff takes an old-style JPEG to have when its directory does not say.</summary>
    private const ulong oldStyleSamples = 3;

    /// <summary>Adds up the strips or tiles the first directory lists.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <exception cref="UnreadableImageException">The JPEGs overlap so much that reading them would take longer than the file.</exception>
    public static TiffWork Of(ReadOnlySpan<byte> tiff)
    {
        var work = OfBlocks(tiff);
        return work with { Total = UInt128.Max(work.Total, TiffDirectory.TileBytes(tiff)) };
    }

    private static TiffWork OfBlocks(ReadOnlySpan<byte> tiff) => TiffDirectory.First(tiff, TiffDirectory.Compression) switch
    {
        jpeg => OfJpegs(tiff),
        oldStyleJpeg => new(OfOldStyleJpeg(tiff)),
        _ => new(OfBytes(tiff)),
    };

    /// <summary>The bytes of the strips or tiles as far as the file holds them. One without a length counts none: libtiff refuses it, unless it is its plane's only one.</summary>
    /// <param name="tiff">The whole file.</param>
    private static UInt128 OfBytes(ReadOnlySpan<byte> tiff)
    {
        var blocks = TiffDirectory.Blocks(tiff);
        UInt128 bytes = 0;
        while (blocks.TryTake(out var offset, out var length))
            bytes += Math.Min(length, (ulong)Rest(tiff, offset).Length);

        return bytes;
    }

    private static TiffWork OfJpegs(ReadOnlySpan<byte> tiff)
    {
        var known = new Dictionary<(ulong Offset, ulong Length), ulong>();
        var blocks = TiffDirectory.Blocks(tiff);
        var read = 0L;
        UInt128 work = 0;
        var largest = 0ul;
        var coefficients = 0ul;
        while (blocks.TryTake(out var offset, out var length))
        {
            var block = Block(tiff, offset, length);
            if (!JpegSegment.IsJpeg(block))
                continue;

            if (!known.TryGetValue((offset, length), out var blockWork))
            {
                var scans = JpegScans.Of(block);
                read += scans.Length;
                if (read > tiff.Length)
                    throw new UnreadableImageException("The JPEGs in the TIFF overlap: together they are longer than the file.");
                blockWork = known[(offset, length)] = Math.Max(scans.Pixels, (ulong)scans.Length);
                largest = Math.Max(largest, scans.FramePixels);
                coefficients = Math.Max(coefficients, scans.CoefficientBytes);
            }

            work += blockWork;
        }

        return new(work, largest, coefficients);
    }

    private static ReadOnlySpan<byte> Rest(ReadOnlySpan<byte> tiff, ulong offset) => tiff[(int)Math.Min(offset, (ulong)tiff.Length)..];

    /// <summary>The bytes of a JPEG; all that is left of the file when the directory gives no length, as libtiff can read that far.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <param name="offset">Where it starts.</param>
    /// <param name="length">Its bytes.</param>
    private static ReadOnlySpan<byte> Block(ReadOnlySpan<byte> tiff, ulong offset, ulong length)
    {
        var rest = Rest(tiff, offset);
        return length == 0 ? rest : rest[..(int)Math.Min(length, (ulong)rest.Length)];
    }

    /// <summary>
    /// The pixels an old-style JPEG with separate planes takes, or the bytes of any when they are more: Magick reads each strip
    /// plane by plane, and at every change of plane libtiff decodes the plane again from its start. One without planes is decoded
    /// once, and its further scans never.
    /// </summary>
    /// <param name="tiff">The whole file.</param>
    private static UInt128 OfOldStyleJpeg(ReadOnlySpan<byte> tiff)
    {
        var planes = OldStylePlanes(tiff);
        var (blocks, blockPixels) = planes == 1 ? (UInt128.One, UInt128.Zero) : TiffDirectory.BlocksOfAPlane(tiff);
        blocks = UInt128.Max(blocks, 1);
        var bytes = (planes * blocks * (ulong)OldStyleStream(tiff).Length) + OldStyleBytes(tiff, blocks);
        return UInt128.Max(planes * blockPixels * (blocks * (blocks + 1) / 2), bytes);
    }

    /// <summary>The JPEG an old-style directory can name beside its strips or tiles, which libtiff goes through before them at every start.</summary>
    /// <param name="tiff">The whole file.</param>
    private static ReadOnlySpan<byte> OldStyleStream(ReadOnlySpan<byte> tiff)
    {
        var offset = TiffDirectory.First(tiff, TiffDirectory.JpegStream) ?? 0;
        return offset == 0 ? default : Block(tiff, offset, TiffDirectory.First(tiff, TiffDirectory.JpegStreamLength) ?? 0);
    }

    /// <summary>The planes libtiff decodes one by one; it takes a picture that lists a single strip to have none, whatever it says of them.</summary>
    /// <param name="tiff">The whole file.</param>
    private static ulong OldStylePlanes(ReadOnlySpan<byte> tiff)
        => TiffDirectory.First(tiff, TiffDirectory.PlanarConfiguration) != TiffDirectory.SeparatePlanes || TiffDirectory.ListsOneStrip(tiff)
            ? 1
            : TiffDirectory.First(tiff, TiffDirectory.SamplesPerPixel) ?? oldStyleSamples;

    /// <summary>The bytes of the strips or tiles, each counted for itself and again for every later one of its plane.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <param name="blocksOfAPlane">The strips or tiles decoded again together.</param>
    private static UInt128 OldStyleBytes(ReadOnlySpan<byte> tiff, UInt128 blocksOfAPlane)
    {
        var blocks = TiffDirectory.Blocks(tiff);
        UInt128 bytes = 0;
        var index = 0ul;
        while (blocks.TryTake(out var offset, out var length))
            bytes += (blocksOfAPlane - (index++ % blocksOfAPlane)) * (ulong)Block(tiff, offset, length).Length;

        return bytes;
    }
}
