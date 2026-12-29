using System.Text;
using System.Xml;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Reads one property from an XMP packet, in time proportional to its length. The packet is read as UTF-8 whatever it declares.</summary>
internal static class XmpPacket
{
    private const string rdfNamespace = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    /// <summary>The text a property has as an element of its description; null when it has none.</summary>
    /// <param name="xmp">The packet.</param>
    /// <param name="propertyNamespace">The property's namespace.</param>
    /// <param name="name">The property's name in it.</param>
    public static string? Element(ReadOnlySpan<byte> xmp, string propertyNamespace, string name)
        => TextOf(xmp, propertyNamespace, name, orAttribute: false);

    /// <summary>The text a property has as an element or an attribute of its description; null when it has none.</summary>
    /// <param name="xmp">The packet.</param>
    /// <param name="propertyNamespace">The property's namespace.</param>
    /// <param name="name">The property's name in it.</param>
    public static string? Property(ReadOnlySpan<byte> xmp, string propertyNamespace, string name)
        => TextOf(xmp, propertyNamespace, name, orAttribute: true);

    /// <summary>Whether a packet spells a property's name, without which it cannot have the property.</summary>
    /// <param name="xmp">The packet.</param>
    /// <param name="name">The property's name in its namespace.</param>
    public static bool Names(ReadOnlySpan<byte> xmp, string name) => xmp.IndexOf(Encoding.UTF8.GetBytes(name)) != -1;

    private static string? TextOf(ReadOnlySpan<byte> xmp, string propertyNamespace, string name, bool orAttribute)
    {
        if (!Names(xmp, name))
            return null;

        string? found = null;
        try
        {
            using var text = new StringReader(Encoding.UTF8.GetString(xmp[Math.Max(xmp.IndexOf((byte)'<'), 0)..]));
            using var reader = XmlReader.Create(text, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
            if (reader.ReadToFollowing("RDF", rdfNamespace))
                found = TextInRdf(reader, propertyNamespace, name, orAttribute);
        }
        catch (XmlException)
        {
            // A malformed packet has no property.
        }

        return found;
    }

    private static string? TextInRdf(XmlReader reader, string propertyNamespace, string name, bool orAttribute)
    {
        var description = reader.Depth + 1;
        while (reader.Read())
        {
            if (orAttribute && reader.Depth == description && reader.GetAttribute(name, propertyNamespace) is { } attribute)
                return attribute;
            if (reader.Depth == description + 1 && reader.NodeType == XmlNodeType.Element
                && reader.LocalName == name && reader.NamespaceURI == propertyNamespace)
            {
                return reader.ReadElementContentAsString();
            }
        }

        return null;
    }
}
