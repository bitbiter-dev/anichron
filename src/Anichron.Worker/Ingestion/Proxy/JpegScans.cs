namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>What decoding a JPEG goes through: the whole picture for each scan.</summary>
/// <param name="Count">Its scans.</param>
/// <param name="ScanPixels">The pixels each decodes, at the largest frame.</param>
/// <param name="FramePixels">The pixels the largest frame declares.</param>
/// <param name="Length">Its bytes, up to its end-of-image marker or the end of the data.</param>
/// <param name="IsWhole">Whether it has an end-of-image marker.</param>
internal readonly record struct JpegScans(ulong Count, ulong ScanPixels, ulong FramePixels, int Length, bool IsWhole)
{
    public ulong Pixels => Count * ScanPixels;

    /// <summary>Reads a JPEG's markers.</summary>
    /// <param name="jpeg">The JPEG from its start-of-image marker on, and what follows it.</param>
    public static JpegScans Of(ReadOnlySpan<byte> jpeg)
    {
        var rest = jpeg[JpegSegment.SignatureLength..];
        var scans = 0ul;
        var scanPixels = 0ul;
        var framePixels = 0ul;
        while (JpegSegment.TryTake(ref rest, out var marker, out _, out var body))
        {
            if (marker == JpegSegment.EndOfImage)
                return new(scans, scanPixels, framePixels, jpeg.Length - rest.Length, true);

            scanPixels = Math.Max(scanPixels, JpegSegment.ScanPixels(marker, body));
            framePixels = Math.Max(framePixels, JpegSegment.FramePixels(marker, body));
            if (marker == JpegSegment.StartOfScan)
                scans++;
        }

        return new(scans, scanPixels, framePixels, jpeg.Length, false);
    }
}
