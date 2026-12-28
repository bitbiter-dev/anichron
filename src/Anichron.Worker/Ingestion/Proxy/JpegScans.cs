namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>What decoding a JPEG goes through: the whole picture for each scan.</summary>
/// <param name="Count">Its scans.</param>
/// <param name="FramePixels">The pixels of its largest frame.</param>
/// <param name="Length">Its bytes, up to its end-of-image marker or the end of the data.</param>
/// <param name="IsWhole">Whether it has an end-of-image marker.</param>
internal readonly record struct JpegScans(ulong Count, ulong FramePixels, int Length, bool IsWhole)
{
    public ulong Pixels => Count * FramePixels;

    /// <summary>Reads a JPEG's markers.</summary>
    /// <param name="jpeg">The JPEG from its start-of-image marker on, and what follows it.</param>
    public static JpegScans Of(ReadOnlySpan<byte> jpeg)
    {
        var rest = jpeg[JpegSegment.SignatureLength..];
        var scans = 0ul;
        var pixels = 0ul;
        while (JpegSegment.TryTake(ref rest, out var marker, out _, out var body))
        {
            if (marker == JpegSegment.EndOfImage)
                return new(scans, pixels, jpeg.Length - rest.Length, true);

            pixels = Math.Max(pixels, JpegSegment.FramePixels(marker, body));
            if (marker == JpegSegment.StartOfScan)
                scans++;
        }

        return new(scans, pixels, jpeg.Length, false);
    }
}
