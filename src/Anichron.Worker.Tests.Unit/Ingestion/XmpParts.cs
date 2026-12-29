using System.Text;
using XmpCore;

namespace Anichron.Worker.Tests.Unit.Ingestion;

/// <summary>Writes XMP packets by hand.</summary>
internal static class XmpParts
{
    public static byte[] XmpDated(string day, string attributes = "")
        => Encoding.UTF8.GetBytes("<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>"
            + $"<rdf:Description xmlns:a='urn:a' xmlns:photoshop='{XmpConstants.NsPhotoshop}' {attributes} photoshop:DateCreated='{day}'/></rdf:RDF></x:xmpmeta>");

    /// <summary>A dated packet with thousands of other attributes on its description.</summary>
    /// <param name="day">Its date.</param>
    public static byte[] CrowdedXmp(string day)
        => XmpDated(day, string.Join(' ', Enumerable.Range(0, 3000).Select(index => $"a:p{index}='v'")));
}
