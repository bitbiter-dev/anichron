using MetadataExtractor.IO;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>
/// The canvas a HEIF's composed images (a <c>grid</c> of tiles, an <c>iovl</c> overlay) are put together on. It is declared
/// in the item's own data, where it can contradict the size its properties give.
/// </summary>
internal static class HeifCanvasSize
{
    private const int gridSizeAt = 4;
    private const int overlaySizeAt = 10;
    private const int longestHeader = overlaySizeAt + 8;

    /// <summary>The most items libheif reads from a file.</summary>
    internal const int ItemLimit = 1000;

    /// <summary>The pixels of the largest canvas; 0 when no image is composed.</summary>
    /// <param name="file">The whole file.</param>
    /// <exception cref="UnreadableImageException">
    /// A composed image's canvas cannot be found, the file lists more items than <see cref="ItemLimit"/>, or a box is smaller
    /// than its header.
    /// </exception>
    /// <exception cref="IncompleteImageException">A box ends after what holds it.</exception>
    public static ulong LargestPixels(ReadOnlySpan<byte> file)
    {
        try
        {
            var largest = 0ul;
            foreach (var meta in Boxes(file, "meta"u8))
                largest = Math.Max(largest, LargestCanvas(IsoBox.AfterVersion(meta), file));
            return largest;
        }
        catch (IOException ex)
        {
            throw Unreadable(ex);
        }
    }

    private static List<byte[]> Boxes(ReadOnlySpan<byte> boxes, ReadOnlySpan<byte> wanted)
    {
        var found = new List<byte[]>();
        while (IsoBox.TryTake(ref boxes, out var type, out var content))
        {
            if (type.SequenceEqual(wanted))
                found.Add(content.ToArray());
        }

        return found;
    }

    private static ulong LargestCanvas(ReadOnlySpan<byte> meta, ReadOnlySpan<byte> file)
    {
        var composed = ComposedItems(meta);
        var largest = 0ul;
        if (composed.Count == 0)
            return largest;

        int[] kinds = [gridSizeAt, overlaySizeAt];

        var itemData = Boxes(meta, "idat"u8);
        foreach (var locations in Boxes(meta, "iloc"u8))
        {
            var reader = new SequentialByteArrayReader(locations);
            var layout = LocationLayout.Read(reader);
            var items = layout.ReadItemNumber(reader);
            if (items > ItemLimit)
                throw TooManyItems();

            for (; items > 0; items--)
            {
                var item = layout.ReadItemNumber(reader);
                var sizesAt = kinds.Where(sizeAt => composed.Contains((item, sizeAt))).ToArray();
                var method = layout.ReadConstructionMethod(reader);
                reader.Skip(2);
                var start = LocationLayout.ReadSized(reader, layout.BaseSize);
                var extents = reader.GetUInt16();
                if (sizesAt.Length == 0)
                {
                    reader.Skip((long)extents * layout.ExtentLength);
                    continue;
                }

                var source = method switch
                {
                    0 => file,
                    1 when itemData is [var only] => only,
                    _ => throw Unreadable(),
                };
                var header = ReadHeader(reader, layout, extents, start, source);
                foreach (var sizeAt in sizesAt)
                    largest = Math.Max(largest, Canvas(header, sizeAt));
            }
        }

        return largest;
    }

    private static HashSet<(uint Id, int SizeAt)> ComposedItems(ReadOnlySpan<byte> meta)
    {
        var composed = new HashSet<(uint Id, int SizeAt)>();
        var left = (long)ItemLimit;
        foreach (var list in Boxes(meta, "iinf"u8))
        {
            var listReader = new SequentialByteArrayReader(list);
            var countSize = listReader.GetByte() == 0 ? 2 : 4;
            listReader.Skip(3);
            var declared = countSize == 2 ? listReader.GetUInt16() : listReader.GetUInt32();
            var entries = Boxes(list.AsSpan(4 + countSize), "infe"u8);
            left -= Math.Max(declared, entries.Count);
            if (left < 0)
                throw TooManyItems();

            foreach (var entry in entries)
            {
                var reader = new SequentialByteArrayReader(entry);
                var version = reader.GetByte();
                reader.Skip(3);
                if (version < 2)
                    continue;
                var id = version == 2 ? reader.GetUInt16() : reader.GetUInt32();
                reader.Skip(2);
                var type = reader.GetBytes(4).AsSpan();
                if (type.SequenceEqual("grid"u8))
                    composed.Add((id, gridSizeAt));
                else if (type.SequenceEqual("iovl"u8))
                    composed.Add((id, overlaySizeAt));
            }
        }

        return composed;
    }

    private static byte[] ReadHeader(
        SequentialByteArrayReader reader, LocationLayout layout, int extents, ulong start, ReadOnlySpan<byte> source)
    {
        var header = new List<byte>();
        for (; extents > 0; extents--)
        {
            reader.Skip(layout.IndexSize);
            var offset = (UInt128)start + LocationLayout.ReadSized(reader, layout.OffsetSize);
            var length = LocationLayout.ReadSized(reader, layout.LengthSize);
            if (length == 0 || offset + length > (ulong)source.Length)
                throw Unreadable();
            header.AddRange(source.Slice((int)offset, (int)Math.Min(length, longestHeader)));
        }

        return [.. header];
    }

    private static ulong Canvas(byte[] header, int sizeAt)
    {
        var reader = new SequentialByteArrayReader(header);
        reader.Skip(1);
        var wide = (reader.GetByte() & 1) == 1;
        reader.Skip(sizeAt - 2);
        return wide ? (ulong)reader.GetUInt32() * reader.GetUInt32() : (ulong)reader.GetUInt16() * reader.GetUInt16();
    }

    private static UnreadableImageException TooManyItems()
        => new($"The HEIF lists more than the {ItemLimit} items its decoder reads.");

    private static UnreadableImageException Unreadable(Exception? cause = null)
        => new("The canvas of a composed HEIF image cannot be read.", cause!);

    /// <summary>How an <c>iloc</c> box writes where each item's data is.</summary>
    /// <param name="Version">The box's version.</param>
    /// <param name="OffsetSize">The bytes of an extent's offset.</param>
    /// <param name="LengthSize">The bytes of an extent's length.</param>
    /// <param name="BaseSize">The bytes of an item's base offset.</param>
    /// <param name="IndexSize">The bytes of an extent's index.</param>
    private readonly record struct LocationLayout(int Version, int OffsetSize, int LengthSize, int BaseSize, int IndexSize)
    {
        public int ExtentLength => IndexSize + OffsetSize + LengthSize;

        public static LocationLayout Read(SequentialByteArrayReader reader)
        {
            var version = reader.GetByte();
            reader.Skip(3);
            var (offset, length) = Math.DivRem(reader.GetByte(), (byte)16);
            var (start, index) = Math.DivRem(reader.GetByte(), (byte)16);
            return new(version, offset, length, start, version == 0 ? 0 : index);
        }

        public uint ReadItemNumber(SequentialByteArrayReader reader) => Version < 2 ? reader.GetUInt16() : reader.GetUInt32();

        public int ReadConstructionMethod(SequentialByteArrayReader reader) => Version == 0 ? 0 : reader.GetUInt16() & 15;

        public static ulong ReadSized(SequentialByteArrayReader reader, int size) => size switch
        {
            0 => 0,
            4 => reader.GetUInt32(),
            8 => reader.GetUInt64(),
            _ => throw Unreadable(),
        };
    }
}
