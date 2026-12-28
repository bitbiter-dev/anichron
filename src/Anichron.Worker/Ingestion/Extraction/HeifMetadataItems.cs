using Anichron.Worker.Ingestion.Proxy;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.IO;
using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>Where a HEIF keeps its EXIF (<c>Exif</c>) and XMP (<c>mime</c>) items.</summary>
internal sealed class HeifMetadataItems
{
    private const int exifOffsetLength = 4;

    private readonly record struct Extent(ulong Offset, ulong Length);

    private readonly Dictionary<uint, string> types = [];
    private readonly Dictionary<uint, Extent> extents = [];
    private ulong listed;
    private ulong located;

    /// <summary>Reads the lists of items (<c>iinf</c>) and of where they are (<c>iloc</c>).</summary>
    /// <param name="stream">The file, positioned at its start.</param>
    /// <exception cref="UnreadableImageException">The file lists more items than <see cref="HeifCanvasSize.ItemLimit"/>.</exception>
    public static HeifMetadataItems Read(Stream stream)
    {
        var items = new HeifMetadataItems();
        HeifAtoms.ProcessMeta(stream, atom =>
        {
            if (atom.TypeString == "iloc")
                items.ReadLocations(atom.Reader);
            else if (atom.TypeString == "iinf")
                items.ReadTypes(atom);
        });
        return items;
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
        var fileLength = (ulong)stream.Length;
        if (offset > fileLength || length > fileLength - offset)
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
        return BinaryPrimitives.TryReadUInt32BigEndian(item, out var offset) && offset <= (uint)(item.Length - exifOffsetLength)
            ? item[(exifOffsetLength + (int)offset)..]
            : [];
    }

    private void ReadTypes(AtomCallbackArgs list)
    {
        list.Reader.Skip(HeifAtoms.FullBoxHeader(list.Reader).Version == 0 ? sizeof(ushort) : sizeof(uint));
        QuickTimeReader.ProcessAtoms(list.Stream, entry =>
        {
            Count(ref listed, 1);
            if (HeifItemEntry.Read(entry.Reader) is { } item)
                types.TryAdd(item.Id, item.Type);
        }, list.BytesLeft);
    }

    private void ReadLocations(SequentialReader reader)
    {
        var layout = HeifLocationLayout.Read(reader);
        var count = layout.ReadItemNumber(reader);
        Count(ref located, count);
        for (; count > 0; count--)
        {
            var item = layout.ReadItemNumber(reader);
            var isInFile = layout.ReadConstructionMethod(reader) == 0;
            reader.Skip(sizeof(ushort));
            var start = HeifLocationLayout.ReadSized(reader, layout.BaseSize);
            var pieces = reader.GetUInt16();
            if (pieces == 1 && isInFile)
            {
                reader.Skip(layout.IndexSize);
                var offset = start + HeifLocationLayout.ReadSized(reader, layout.OffsetSize);
                extents.TryAdd(item, new(offset, HeifLocationLayout.ReadSized(reader, layout.LengthSize)));
            }
            else
            {
                reader.Skip((long)pieces * layout.ExtentLength);
            }
        }
    }

    private static void Count(ref ulong items, uint more)
    {
        items += more;
        if (items > HeifCanvasSize.ItemLimit)
            throw HeifCanvasSize.TooManyItems();
    }
}
