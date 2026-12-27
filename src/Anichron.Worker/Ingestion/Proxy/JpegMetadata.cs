namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Takes a JPEG's comments and application segments out, up to those its colours need.</summary>
internal static class JpegMetadata
{
    /// <summary>The most segments an ICC profile is split over: each is numbered in one byte, from 1.</summary>
    internal const int ProfileSegmentLimit = 255;

    private const byte jfif = 0xE0;
    private const byte app1 = 0xE1;
    private const byte app2 = 0xE2;
    private const byte adobe = 0xEE;
    private const byte lastApp = 0xEF;
    private const byte comment = 0xFE;

    /// <summary>The file as Magick gets it, and the orientation its metadata gave.</summary>
    /// <param name="jpeg">The whole file, up to its end marker at least.</param>
    public static BarePicture Strip(byte[] jpeg)
    {
        List<Range> dropped = [];
        ReadOnlySpan<byte> exif = default;
        ReadOnlySpan<byte> xmp = default;
        var xmpHeader = "http://ns.adobe.com/xap/1.0/\0"u8;
        var profileSegments = 0;
        ReadOnlySpan<byte> rest = jpeg.AsSpan(JpegSegment.SignatureLength);
        while (JpegSegment.TryTake(ref rest, out var marker, out var length, out var body) && marker != JpegSegment.EndOfImage)
        {
            if (marker == app1 && body.StartsWith("Exif\0\0"u8))
                exif = body;
            else if (marker == app1 && body.StartsWith(xmpHeader))
                xmp = body[xmpHeader.Length..];

            var isProfile = marker == app2 && body.StartsWith("ICC_PROFILE\0"u8) && ++profileSegments <= ProfileSegmentLimit;
            if (IsMetadata(marker) && !isProfile)
                dropped.Add((jpeg.Length - rest.Length - length)..(jpeg.Length - rest.Length));
        }

        return new(BarePicture.Without(jpeg, dropped), EmbeddedOrientation.OfExif(exif) ?? EmbeddedOrientation.OfXmp(xmp));
    }

    private static bool IsMetadata(byte marker) => marker is comment or (> jfif and <= lastApp and not adobe);
}
