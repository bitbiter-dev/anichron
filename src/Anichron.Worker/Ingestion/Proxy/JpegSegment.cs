using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The marker segments a JPEG is made of.</summary>
internal static class JpegSegment
{
    public const int SignatureLength = 2;
    public const byte EndOfImage = 0xD9;
    public const byte StartOfScan = 0xDA;
    private const byte markerPrefix = 0xFF;
    private const int lengthField = 2;

    /// <summary>Takes the first segment off <paramref name="jpeg"/>, and what is before it; false when none is left.</summary>
    /// <param name="jpeg">The rest of the file, left at what follows the segment.</param>
    /// <param name="marker">The segment's marker.</param>
    /// <param name="length">The bytes of the whole segment, fill bytes before its marker included.</param>
    /// <param name="body">What the segment holds after its length.</param>
    /// <remarks>As libjpeg does, it takes a reserved marker for one without a length, so no segment hides behind it.</remarks>
    public static bool TryTake(scoped ref ReadOnlySpan<byte> jpeg, out byte marker, out int length, out ReadOnlySpan<byte> body)
    {
        marker = 0;
        length = 0;
        body = default;
        var prefix = jpeg.IndexOf(markerPrefix);
        if (prefix < 0)
            return false;

        var segment = jpeg[prefix..];
        if (segment.TrimStart(markerPrefix) is not [var code, .. var rest])
            return false;

        marker = code;
        if (marker is >= 0xC0 and not (>= 0xD0 and <= 0xD7) and not EndOfImage)
        {
            var end = Math.Min(Math.Max(DeclaredLength(rest), lengthField), rest.Length);
            body = rest[Math.Min(lengthField, end)..end];
            rest = rest[end..];
        }

        length = segment.Length - rest.Length;
        jpeg = rest;
        return true;
    }

    public static bool IsJpeg(ReadOnlySpan<byte> file) => file is [markerPrefix, 0xD8, ..];

    private static int DeclaredLength(ReadOnlySpan<byte> segment)
        => BinaryPrimitives.TryReadUInt16BigEndian(segment, out var length) ? length : 0;
}
