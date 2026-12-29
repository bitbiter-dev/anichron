using Anichron.Worker.Ingestion.Proxy;
using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>Where a HEIF keeps its EXIF (<c>Exif</c>) and XMP (<c>mime</c>) items.</summary>
internal sealed class HeifMetadataItems
{
    private const int exifOffsetLength = 4;

    private readonly Dictionary<uint, string> types = [];
    private readonly Dictionary<uint, HeifExtent> extents = [];

    private HeifMetadataItems(HeifItemTable table)
    {
        foreach (var item in table.Items.OfType<HeifItem>())
            types.TryAdd(item.Id, item.Type);
        try
        {
            foreach (var place in table.Places().Where(place => place is { Pieces: 1, ConstructionMethod: 0 }))
            {
                foreach (var extent in place.Extents())
                    extents.TryAdd(place.Id, extent);
            }
        }
        catch (IOException)
        {
            // The items whose places were read are kept.
        }
    }

    /// <summary>Reads which items there are, and where, up to a place that cannot be read.</summary>
    /// <param name="stream">The file, positioned at its start.</param>
    /// <exception cref="UnreadableImageException">The file lists more items than <see cref="HeifItemTable.ItemLimit"/>, or its list of items is broken.</exception>
    /// <exception cref="IncompleteImageException">A box ends after what holds it.</exception>
    public static HeifMetadataItems Read(Stream stream)
    {
        var table = new HeifItemTable();
        HeifAtoms.ProcessMeta(stream, atom =>
        {
            if (atom.TypeString == "iinf")
                table.AddItems(atom.Reader.GetBytes((int)atom.BytesLeft), at: 0);
            else if (atom.TypeString == "iloc")
                table.AddPlaces(atom.Reader.GetBytes((int)atom.BytesLeft));
        });
        return new(table);
    }

    /// <summary>The item of a type that is first in the file; null when it has none, or not in one whole piece.</summary>
    /// <param name="type">The four characters of the type.</param>
    /// <param name="stream">The file.</param>
    public byte[]? First(string type, Stream stream)
    {
        var places = types.Where(item => item.Value == type && extents.ContainsKey(item.Key)).Select(item => extents[item.Key]).ToList();
        if (places.Count == 0)
            return null;

        var (offset, length) = places.MinBy(extent => extent.Offset);
        if (offset + length > (ulong)stream.Length)
            return null;

        stream.Position = (long)offset;
        var item = new byte[length];
        stream.ReadExactly(item);
        return item;
    }

    /// <summary>The EXIF block an <c>Exif</c> item holds after the offset it starts with, which some files leave out.</summary>
    /// <param name="item">What the item holds.</param>
    public static byte[] WithoutOffset(byte[] item)
    {
        if (item is [(byte)'M', (byte)'M', ..] or [(byte)'I', (byte)'I', ..])
            return item;
        return BinaryPrimitives.TryReadUInt32BigEndian(item, out var offset)
            ? item[(int)Math.Min((long)offset + exifOffsetLength, item.Length)..]
            : [];
    }
}
