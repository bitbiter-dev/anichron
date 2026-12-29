using System.Runtime.InteropServices;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Takes a JPEG's comments and application segments out, up to those its colours need.</summary>
internal static class JpegMetadata
{
    /// <summary>The most segments an ICC profile is split over: each is numbered in one byte, from 1.</summary>
    private const int profileSegmentLimit = 255;

    private const byte jfif = 0xE0;
    private const byte app1 = 0xE1;
    private const byte app2 = 0xE2;
    private const byte app13 = 0xED;
    private const byte adobe = 0xEE;
    private const byte lastApp = 0xEF;
    private const byte comment = 0xFE;

    /// <summary>What an APP1 segment that holds XMP starts with.</summary>
    internal static ReadOnlySpan<byte> XmpHeader => "http://ns.adobe.com/xap/1.0/\0"u8;

    /// <summary>What an APP13 segment that holds Photoshop resource blocks starts with.</summary>
    internal static ReadOnlySpan<byte> PhotoshopHeader => "Photoshop 3.0\0"u8;

    /// <summary>The file as Magick gets it, and the orientation its metadata gave.</summary>
    /// <param name="jpeg">The whole file, up to its end marker at least.</param>
    public static BarePicture Strip(byte[] jpeg)
    {
        List<Range> dropped = [];
        ReadOnlySpan<byte> exif = default;
        ReadOnlySpan<byte> xmp = default;
        List<byte> photoshop = [];
        var profileSegments = 0;
        ReadOnlySpan<byte> rest = jpeg.AsSpan(JpegSegment.SignatureLength);
        while (JpegSegment.TryTake(ref rest, out var marker, out var length, out var body) && marker != JpegSegment.EndOfImage)
        {
            if (marker == app1 && exif.IsEmpty && EmbeddedOrientation.IsExif(body))
                exif = body;
            else if (marker == app1 && body.StartsWith(XmpHeader))
                xmp = body[XmpHeader.Length..];
            else if (marker == app13 && body.StartsWith(PhotoshopHeader))
                photoshop.AddRange(body[PhotoshopHeader.Length..]);

            var isProfile = marker == app2 && body.StartsWith("ICC_PROFILE\0"u8) && ++profileSegments <= profileSegmentLimit;
            if (IsMetadata(marker) && !isProfile)
                dropped.Add((jpeg.Length - rest.Length - length)..(jpeg.Length - rest.Length));
        }

        return new EmbeddedMetadata { Exif = exif, Xmp = xmp, Photoshop = CollectionsMarshal.AsSpan(photoshop) }.Of(BarePicture.Without(jpeg, dropped));
    }

    private static bool IsMetadata(byte marker) => marker is comment or (> jfif and <= lastApp and not adobe);
}
