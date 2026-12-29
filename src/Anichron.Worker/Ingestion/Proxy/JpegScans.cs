namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>What decoding a JPEG goes through: the whole picture for each scan.</summary>
/// <param name="Count">Its scans.</param>
/// <param name="ScanPixels">The pixels each decodes, at the largest frame.</param>
/// <param name="FramePixels">The pixels the largest frame declares.</param>
/// <param name="CoefficientBytes">
/// What libjpeg holds of the whole picture beside its pixels until the last scan; 0 when one scan has all of it, which is decoded as it is read.
/// </param>
/// <param name="Length">Its bytes, up to its end-of-image marker or the end of the data.</param>
/// <param name="IsWhole">Whether it has an end-of-image marker.</param>
internal readonly record struct JpegScans(ulong Count, ulong ScanPixels, ulong FramePixels, ulong CoefficientBytes, int Length, bool IsWhole)
{
    public ulong Pixels => Count * ScanPixels;

    /// <summary>Reads a JPEG's markers.</summary>
    /// <param name="jpeg">The JPEG from its start-of-image marker on, and what follows it.</param>
    public static JpegScans Of(ReadOnlySpan<byte> jpeg)
    {
        var rest = jpeg[JpegSegment.SignatureLength..];
        var most = default(JpegFrame);
        var scans = 0ul;
        var holdsCoefficients = false;
        var isWhole = false;
        while (!isWhole && JpegSegment.TryTake(ref rest, out var marker, out _, out var body))
        {
            most = most.MostOf(JpegFrame.Of(marker, body));
            if (marker == JpegSegment.StartOfScan)
            {
                scans++;
                holdsCoefficients |= (body is [var components, ..] ? components : 0) < most.Components;
            }

            isWhole = marker == JpegSegment.EndOfImage;
        }

        return new(
            scans,
            most.ScanPixels,
            most.Pixels,
            holdsCoefficients || most.IsProgressive ? most.CoefficientBytes : 0,
            isWhole ? jpeg.Length - rest.Length : jpeg.Length,
            isWhole);
    }
}
