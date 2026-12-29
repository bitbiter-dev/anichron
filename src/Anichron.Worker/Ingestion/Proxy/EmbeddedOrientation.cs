using System.Globalization;
using System.Text;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Reads the EXIF orientation from the metadata a picture carries, in time proportional to its length.</summary>
internal static class EmbeddedOrientation
{
    private const string tiffNamespace = "http://ns.adobe.com/tiff/1.0/";

    /// <summary>What a JPEG's EXIF starts with, and what other formats may put before theirs.</summary>
    public static ReadOnlySpan<byte> ExifHeader => "Exif\0\0"u8;

    /// <summary>Whether a segment is an EXIF block with a TIFF in it.</summary>
    /// <param name="segment">The segment's body.</param>
    public static bool IsExif(ReadOnlySpan<byte> segment) => segment.StartsWith(ExifHeader) && TiffDirectory.IsTiff(segment[ExifHeader.Length..]);

    /// <summary>The orientation of an EXIF block; null when it has none.</summary>
    /// <param name="exif">The block, with or without its <c>Exif</c> header.</param>
    public static uint? OfExif(ReadOnlySpan<byte> exif)
    {
        return TiffDirectory.Orientation(exif.StartsWith(ExifHeader) ? exif[ExifHeader.Length..] : exif);
    }

    /// <summary>The orientation an XMP packet has as an element of its description; null when it has none.</summary>
    /// <param name="xmp">The packet. It is read as UTF-8 whatever it declares, as Magick reads it.</param>
    public static uint? OfXmp(ReadOnlySpan<byte> xmp)
        => XmpPacket.Element(xmp, tiffNamespace, "Orientation") is { } orientation ? Number(Encoding.UTF8.GetBytes(orientation)) : null;

    /// <summary>The number a text property holds; null when it is none.</summary>
    /// <param name="text">The property's text.</param>
    public static uint? Number(ReadOnlySpan<byte> text)
        => uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;
}
