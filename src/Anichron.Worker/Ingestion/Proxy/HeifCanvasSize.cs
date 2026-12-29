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

    /// <summary>The pixels of the largest canvas; 0 when no image is composed.</summary>
    /// <param name="file">The whole file.</param>
    /// <exception cref="UnreadableImageException">
    /// A composed image's canvas cannot be found, the file lists more items than <see cref="HeifItemTable.ItemLimit"/>, its list of items is cut
    /// short, or a box is smaller than its header.
    /// </exception>
    /// <exception cref="IncompleteImageException">A box ends after what holds it.</exception>
    public static ulong LargestPixels(ReadOnlySpan<byte> file)
    {
        try
        {
            var largest = 0ul;
            foreach (var meta in IsoBox.ContentsOf(file, "meta"u8))
                largest = Math.Max(largest, LargestCanvas(IsoBox.AfterVersion(meta), file));
            return largest;
        }
        catch (IOException ex)
        {
            throw Unreadable(ex);
        }
    }

    private static ulong LargestCanvas(ReadOnlySpan<byte> meta, ReadOnlySpan<byte> file)
    {
        var table = HeifItemTable.Read(meta);
        var composed = ComposedItems(table);
        var largest = 0ul;
        if (composed.Count == 0)
            return largest;

        int[] kinds = [gridSizeAt, overlaySizeAt];

        var itemData = IsoBox.ContentsOf(meta, "idat"u8);
        foreach (var place in table.Places())
        {
            var sizesAt = kinds.Where(sizeAt => composed.Contains((place.Id, sizeAt))).ToArray();
            if (sizesAt.Length == 0)
                continue;

            var source = place.ConstructionMethod switch
            {
                0 => file,
                1 when itemData is [var only] => only,
                _ => throw Unreadable(),
            };
            var header = ReadHeader(place, source);
            foreach (var sizeAt in sizesAt)
                largest = Math.Max(largest, Canvas(header, sizeAt));
        }

        return largest;
    }

    private static HashSet<(uint Id, int SizeAt)> ComposedItems(HeifItemTable table)
    {
        var composed = new HashSet<(uint Id, int SizeAt)>();
        foreach (var item in table.Items)
        {
            if (item?.Type == "grid")
                composed.Add((item.Id, gridSizeAt));
            else if (item?.Type == "iovl")
                composed.Add((item.Id, overlaySizeAt));
        }

        return composed;
    }

    private static byte[] ReadHeader(HeifItemPlace place, ReadOnlySpan<byte> source)
    {
        var header = new List<byte>();
        foreach (var (offset, length) in place.Extents())
        {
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

    private static UnreadableImageException Unreadable(Exception? cause = null)
        => new("The canvas of a composed HEIF image cannot be read.", cause!);
}
