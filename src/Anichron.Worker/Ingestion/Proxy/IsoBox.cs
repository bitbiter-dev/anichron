using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The boxes of an ISO base media file, which a HEIF is.</summary>
internal static class IsoBox
{
    private const int typeLength = 4;
    private const int boxHeader = 8;
    private const int largeBoxHeader = 16;
    private const int versionAndFlags = 4;

    /// <summary>Takes the first box off <paramref name="boxes"/>; false at their end.</summary>
    /// <param name="boxes">The boxes, left at the one after.</param>
    /// <param name="type">The four characters of the box's type.</param>
    /// <param name="content">What the box holds after its header.</param>
    /// <exception cref="IncompleteImageException">The box ends after <paramref name="boxes"/> do.</exception>
    /// <exception cref="UnreadableImageException">The box is smaller than its header.</exception>
    public static bool TryTake(ref ReadOnlySpan<byte> boxes, out ReadOnlySpan<byte> type, out ReadOnlySpan<byte> content)
    {
        type = content = default;
        if (AtEnd(boxes))
            return false;
        var (header, size) = Extent(boxes);
        if (size < (ulong)header)
            throw new UnreadableImageException("A HEIF box is smaller than its header.");
        if (size > (ulong)boxes.Length)
            throw EndsEarly();

        type = boxes[typeLength..boxHeader];
        content = boxes[header..(int)size];
        boxes = boxes[(int)size..];
        return true;
    }

    /// <summary>What each box of one type holds.</summary>
    /// <param name="boxes">The boxes.</param>
    /// <param name="wanted">The four characters of the type.</param>
    /// <exception cref="IncompleteImageException">A box ends after <paramref name="boxes"/> do.</exception>
    /// <exception cref="UnreadableImageException">A box is smaller than its header.</exception>
    public static List<byte[]> ContentsOf(ReadOnlySpan<byte> boxes, ReadOnlySpan<byte> wanted)
    {
        var found = new List<byte[]>();
        while (TryTake(ref boxes, out var type, out var content))
        {
            if (type.SequenceEqual(wanted))
                found.Add(content.ToArray());
        }

        return found;
    }

    /// <summary>What a box holds after its version and flags.</summary>
    /// <param name="content">The box's content.</param>
    public static ReadOnlySpan<byte> AfterVersion(ReadOnlySpan<byte> content) => content[Math.Min(versionAndFlags, content.Length)..];

    private static bool AtEnd(ReadOnlySpan<byte> boxes)
        => boxes.IsEmpty || (boxes.Length < boxHeader && BinaryPrimitives.TryReadUInt32BigEndian(boxes, out var size) && size == 0);

    private static (int Header, ulong Size) Extent(ReadOnlySpan<byte> box)
    {
        if (!BinaryPrimitives.TryReadUInt32BigEndian(box, out var compactSize))
            throw EndsEarly();
        return compactSize switch
        {
            0 => (boxHeader, (ulong)box.Length),
            1 => (largeBoxHeader, LargeSize(box[Math.Min(boxHeader, box.Length)..])),
            _ => (boxHeader, compactSize),
        };
    }

    private static ulong LargeSize(ReadOnlySpan<byte> field)
        => BinaryPrimitives.TryReadUInt64BigEndian(field, out var size) ? size : throw EndsEarly();

    private static IncompleteImageException EndsEarly()
        => new("The image data is incomplete: a HEIF box ends after the file or the box that holds it.");
}
