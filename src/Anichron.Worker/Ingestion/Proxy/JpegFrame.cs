using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>What a JPEG's frame header declares.</summary>
/// <param name="Pixels">Its pixels.</param>
/// <param name="ScanPixels">The pixels a scan of it decodes: its sides filled up to whole blocks.</param>
/// <param name="CoefficientBytes">What the coefficients of all its components take.</param>
/// <param name="Components">Its components.</param>
/// <param name="IsProgressive">Whether its scans refine one another.</param>
internal readonly record struct JpegFrame(ulong Pixels, ulong ScanPixels, ulong CoefficientBytes, int Components, bool IsProgressive)
{
    private const byte huffmanTable = 0xC4;
    private const byte jpegExtension = 0xC8;
    private const byte arithmeticConditioning = 0xCC;
    private const int firstSampling = 7;
    private const int componentLength = 3;
    private const ulong blockSide = 8;
    private const ulong blockPixels = blockSide * blockSide;

    /// <summary>Reads a segment; everything is 0 when it is no frame header.</summary>
    /// <param name="marker">The segment's marker.</param>
    /// <param name="body">What the segment holds after its length.</param>
    public static JpegFrame Of(byte marker, ReadOnlySpan<byte> body)
    {
        if (marker is not (>= 0xC0 and <= 0xCF and not (huffmanTable or jpegExtension or arithmeticConditioning)) || body is not [_, _, _, _, _, ..])
            return default;

        var across = 1ul;
        var down = 1ul;
        var blocks = 0ul;
        for (var sampling = firstSampling; sampling < body.Length; sampling += componentLength)
        {
            var (horizontal, vertical) = Math.DivRem((ulong)body[sampling], 16);
            across = Math.Max(across, horizontal);
            down = Math.Max(down, vertical);
            blocks += horizontal * vertical;
        }

        var height = BinaryPrimitives.ReadUInt16BigEndian(body[1..]);
        var width = BinaryPrimitives.ReadUInt16BigEndian(body[3..]);
        var units = Units(height, down) * Units(width, across);
        return new(
            (ulong)height * width,
            units * across * down * blockPixels,
            units * blocks * blockPixels * sizeof(short),
            body[5..] is [var components, ..] ? components : 0,
            marker % 4 == 2);
    }

    /// <summary>The larger of each value, for a JPEG that declares more than one frame.</summary>
    /// <param name="other">Another frame of the JPEG.</param>
    public JpegFrame MostOf(JpegFrame other) => new(
        Math.Max(Pixels, other.Pixels),
        Math.Max(ScanPixels, other.ScanPixels),
        Math.Max(CoefficientBytes, other.CoefficientBytes),
        Math.Max(Components, other.Components),
        IsProgressive || other.IsProgressive);

    private static ulong Units(ushort side, ulong sampling) => (side + (sampling * blockSide) - 1) / (sampling * blockSide);
}
