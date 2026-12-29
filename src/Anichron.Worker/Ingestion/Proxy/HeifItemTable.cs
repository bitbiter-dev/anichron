using MetadataExtractor.IO;
using System.Buffers.Binary;
using System.Text;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The items a HEIF lists (<c>iinf</c>), and where they are (<c>iloc</c>), from as many of its boxes as are added.</summary>
internal sealed class HeifItemTable
{
    /// <summary>The most items libheif reads from a file.</summary>
    internal const int ItemLimit = 1000;

    private const int versionAndFlags = 4;
    private const int typeLength = 4;

    private readonly List<HeifItem?> items = [];
    private readonly List<byte[]> locations = [];
    private long left = ItemLimit;

    /// <summary>The items, null for one whose <c>infe</c> box names no type.</summary>
    public IReadOnlyList<HeifItem?> Items => items;

    /// <summary>Reads the items of a <c>meta</c> box.</summary>
    /// <param name="meta">What the box holds after its version.</param>
    /// <exception cref="UnreadableImageException">There are more than <see cref="ItemLimit"/>, the list is cut short, or a box is smaller than its header.</exception>
    /// <exception cref="IncompleteImageException">A box ends after what holds it.</exception>
    public static HeifItemTable Read(ReadOnlySpan<byte> meta)
    {
        var table = new HeifItemTable();
        var boxes = meta;
        while (IsoBox.TryTake(ref boxes, out var type, out var content))
        {
            if (type.SequenceEqual("iinf"u8))
            {
                meta.Overlaps(content, out var at);
                table.AddItems(content, at);
            }
            else if (type.SequenceEqual("iloc"u8))
            {
                table.AddPlaces(content.ToArray());
            }
        }

        return table;
    }

    /// <summary>Adds the items of an <c>iinf</c> box.</summary>
    /// <param name="list">What the box holds.</param>
    /// <param name="at">Where that is in the <c>meta</c> box, after the box's version.</param>
    /// <exception cref="UnreadableImageException">There are more than <see cref="ItemLimit"/> now, the list is cut short, or a box is smaller than its header.</exception>
    /// <exception cref="IncompleteImageException">A box ends after what holds it.</exception>
    public void AddItems(ReadOnlySpan<byte> list, int at)
    {
        var countLength = list is [0, ..] ? sizeof(ushort) : sizeof(uint);
        if (list.Length < versionAndFlags + countLength)
            throw CutShort();

        var before = items.Count;
        var entries = list[(versionAndFlags + countLength)..];
        while (IsoBox.TryTake(ref entries, out var type, out var entry))
        {
            if (!type.SequenceEqual("infe"u8))
                continue;
            list.Overlaps(entry, out var entryAt);
            items.Add(Item(entry, at + entryAt));
        }

        left = Counted(left, Math.Max(Number(list[versionAndFlags..], countLength), items.Count - before));
    }

    /// <summary>Adds an <c>iloc</c> box, which <see cref="Places"/> reads.</summary>
    /// <param name="list">What the box holds.</param>
    public void AddPlaces(byte[] list) => locations.Add(list);

    /// <summary>Where each item is, in the order listed.</summary>
    /// <exception cref="UnreadableImageException">There are more than <see cref="ItemLimit"/>.</exception>
    /// <exception cref="IOException">A list is cut short, or gives its numbers in a size no such number has.</exception>
    public IEnumerable<HeifItemPlace> Places()
    {
        var uncounted = (long)ItemLimit;
        foreach (var list in locations)
        {
            var reader = new SequentialByteArrayReader(list);
            var layout = HeifLocationLayout.Read(reader);
            var count = layout.ReadItemNumber(reader);
            uncounted = Counted(uncounted, count);
            for (; count > 0; count--)
                yield return new(reader, layout);
        }
    }

    private static long Counted(long left, long more)
        => more <= left ? left - more : throw new UnreadableImageException($"The HEIF lists more than the {ItemLimit} items its decoder reads.");

    private static HeifItem? Item(ReadOnlySpan<byte> entry, int at)
    {
        if (entry is [0 or 1, ..])
            return null;

        var idLength = entry is [2, ..] ? sizeof(ushort) : sizeof(uint);
        var typeAt = versionAndFlags + idLength + sizeof(ushort);
        if (entry.Length < typeAt + typeLength)
            throw CutShort();

        return new(Number(entry[versionAndFlags..], idLength), Encoding.ASCII.GetString(entry.Slice(typeAt, typeLength)), at + typeAt);
    }

    private static uint Number(ReadOnlySpan<byte> at, int length)
        => length == sizeof(ushort) ? BinaryPrimitives.ReadUInt16BigEndian(at) : BinaryPrimitives.ReadUInt32BigEndian(at);

    private static UnreadableImageException CutShort() => new("A HEIF's list of its items is cut short.");
}
