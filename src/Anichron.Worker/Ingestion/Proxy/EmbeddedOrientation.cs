using System.Buffers.Binary;
using System.Globalization;
using System.Xml;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Reads the EXIF orientation from the metadata a picture carries, in time proportional to its length.</summary>
internal static class EmbeddedOrientation
{
    private const string tiffNamespace = "http://ns.adobe.com/tiff/1.0/";
    private const int propertyDepth = 3;
    private const ushort exifResource = 1058;
    private const ushort xmpResource = 1060;

    /// <summary>The orientation of an EXIF block; null when it has none.</summary>
    /// <param name="exif">The block, with or without its <c>Exif</c> header.</param>
    public static uint? OfExif(ReadOnlySpan<byte> exif)
    {
        var header = "Exif\0\0"u8;
        return TiffDirectory.Orientation(exif.StartsWith(header) ? exif[header.Length..] : exif);
    }

    /// <summary>The orientation an XMP packet has as an element of its description; null when it has none.</summary>
    /// <param name="xmp">The packet.</param>
    public static uint? OfXmp(ReadOnlySpan<byte> xmp)
    {
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(xmp.ToArray()), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            while (reader.Read())
            {
                if (reader is { NodeType: XmlNodeType.Element, Depth: propertyDepth, LocalName: "Orientation", NamespaceURI: tiffNamespace })
                    return Number(reader.ReadElementContentAsString());
            }

            return null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>The orientation of the EXIF or XMP among Photoshop's image resources; null when they have none.</summary>
    /// <param name="resources">The resource blocks.</param>
    public static uint? OfPhotoshop(ReadOnlySpan<byte> resources)
    {
        uint? exif = null;
        uint? xmp = null;
        while (TryTakeResource(ref resources, out var id, out var data))
        {
            if (id == exifResource)
                exif = OfExif(data);
            else if (id == xmpResource)
                xmp = OfXmp(data);
        }

        return exif ?? xmp;
    }

    /// <summary>The number a text property holds; null when it is none.</summary>
    /// <param name="text">The property's text.</param>
    public static uint? Number(string text)
        => uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static bool TryTakeResource(ref ReadOnlySpan<byte> resources, out ushort id, out ReadOnlySpan<byte> data)
    {
        id = 0;
        data = default;
        if (!resources.StartsWith("8BIM"u8) || resources.Length < 7)
            return false;

        id = BinaryPrimitives.ReadUInt16BigEndian(resources[4..]);
        var name = 1 + resources[6];
        var size = resources[Math.Min(6 + name + (name % 2), resources.Length)..];
        if (!BinaryPrimitives.TryReadUInt32BigEndian(size, out var length) || length > (uint)(size.Length - sizeof(uint)))
            return false;

        data = size.Slice(sizeof(uint), (int)length);
        var after = sizeof(uint) + data.Length;
        resources = size[Math.Min(after + (after % 2), size.Length)..];
        return true;
    }
}
