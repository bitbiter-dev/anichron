using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.IO;
using System.Buffers.Binary;
using System.Text;

namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>Where a HEIF keeps its EXIF (<c>Exif</c>) and XMP (<c>mime</c>) items.</summary>
internal sealed class HeifMetadataItems
{
    private const int typeLength = 4;
    private const int exifOffsetLength = 4;

    private readonly record struct Extent(ulong Offset, ulong Length);

    private readonly Dictionary<uint, string> types = [];
    private readonly Dictionary<uint, Extent> extents = [];

    /// <summary>Reads the lists of items (<c>iinf</c>) and of where they are (<c>iloc</c>).</summary>
    /// <param name="stream">The file, positioned at its start.</param>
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
        var located = types.Where(item => item.Value == type && extents.ContainsKey(item.Key)).Select(item => extents[item.Key]).ToList();
        if (located.Count == 0)
            return null;

        var (offset, length) = located.MinBy(extent => extent.Offset);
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
            var version = HeifAtoms.FullBoxHeader(entry.Reader).Version;
            if (version < 2)
                return;
            var item = version == 2 ? entry.Reader.GetUInt16() : entry.Reader.GetUInt32();
            entry.Reader.Skip(sizeof(ushort));
            types.TryAdd(item, entry.Reader.GetString(typeLength, Encoding.ASCII));
        }, list.BytesLeft);
    }

    private void ReadLocations(SequentialReader reader)
    {
        var version = HeifAtoms.FullBoxHeader(reader).Version;
        var sizes = reader.GetUInt16();
        var (offsetSize, lengthSize, baseSize, indexSize) = (sizes >> 12, (sizes >> 8) & 0xF, (sizes >> 4) & 0xF, version == 0 ? 0 : sizes & 0xF);
        var count = version < 2 ? reader.GetUInt16() : reader.GetUInt32();
        for (var entry = 0u; entry < count; entry++)
        {
            var item = version < 2 ? reader.GetUInt16() : reader.GetUInt32();
            var isInFile = version == 0 || (reader.GetUInt16() & 0xF) == 0;
            reader.Skip(sizeof(ushort));
            var start = Number(reader, baseSize);
            var pieces = reader.GetUInt16();
            if (pieces == 1 && isInFile)
            {
                reader.Skip(indexSize);
                extents.TryAdd(item, new(start + Number(reader, offsetSize), Number(reader, lengthSize)));
            }
            else
            {
                reader.Skip((long)pieces * (indexSize + offsetSize + lengthSize));
            }
        }
    }

    private static ulong Number(SequentialReader reader, int size) => size switch
    {
        0 => 0,
        4 => reader.GetUInt32(),
        8 => reader.GetUInt64(),
        _ => throw new IOException("A HEIF gives its items' places in numbers of neither 4 nor 8 bytes."),
    };
}
