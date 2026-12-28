namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>What decoding the JPEGs in a TIFF's strips or tiles goes through.</summary>
/// <param name="Work">For every strip or tile, those that share their bytes included, the pixels of its scans, or its bytes when they are more.</param>
/// <param name="LargestFrame">The pixels of the largest JPEG, which libjpeg can hold whole however small its strip is.</param>
internal readonly record struct TiffJpegs(UInt128 Work, ulong LargestFrame)
{
    private const ulong oldStyleJpeg = 6;
    private const ulong jpeg = 7;

    /// <summary>The samples libtiff takes an old-style JPEG to have when its directory does not say.</summary>
    private const ulong oldStyleSamples = 3;

    /// <summary>Reads the JPEGs the first directory lists; none when it has another compression.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <exception cref="UnreadableImageException">The JPEGs overlap so much that reading them would take longer than the file.</exception>
    public static TiffJpegs Of(ReadOnlySpan<byte> tiff) => TiffDirectory.First(tiff, TiffDirectory.Compression) switch
    {
        jpeg => InBlocks(tiff),
        oldStyleJpeg => new(OldStylePixels(tiff), 0),
        _ => default,
    };

    private static TiffJpegs InBlocks(ReadOnlySpan<byte> tiff)
    {
        var known = new Dictionary<(ulong Offset, ulong Length), ulong>();
        var blocks = TiffDirectory.Blocks(tiff);
        var read = 0L;
        UInt128 work = 0;
        var largest = 0ul;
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
            }

            work += blockWork;
        }

        return new(work, largest);
    }

    /// <summary>The bytes of a strip or tile; all that is left of the file when it gives no length, as libtiff then guesses one.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <param name="offset">Where it starts.</param>
    /// <param name="length">Its bytes.</param>
    private static ReadOnlySpan<byte> Block(ReadOnlySpan<byte> tiff, ulong offset, ulong length)
    {
        var rest = tiff[(int)Math.Min(offset, (ulong)tiff.Length)..];
        return length == 0 ? rest : rest[..(int)Math.Min(length, (ulong)rest.Length)];
    }

    /// <summary>
    /// The pixels an old-style JPEG with separate planes takes: Magick reads each strip plane by plane, and at every change
    /// of plane libtiff decodes the plane again from its start. One without planes is decoded once, and its further scans never;
    /// libtiff takes one that lists a single strip for that, whatever it says of its planes.
    /// </summary>
    /// <param name="tiff">The whole file.</param>
    private static UInt128 OldStylePixels(ReadOnlySpan<byte> tiff)
    {
        var planes = TiffDirectory.First(tiff, TiffDirectory.SamplesPerPixel) ?? oldStyleSamples;
        if (planes == 1 || TiffDirectory.First(tiff, TiffDirectory.PlanarConfiguration) != TiffDirectory.SeparatePlanes)
            return 0;
        if (TiffDirectory.ListsOneStrip(tiff))
            return 0;

        var (blocks, blockPixels) = TiffDirectory.BlocksOfAPlane(tiff);
        return planes * blockPixels * (blocks * (blocks + 1) / 2);
    }
}
