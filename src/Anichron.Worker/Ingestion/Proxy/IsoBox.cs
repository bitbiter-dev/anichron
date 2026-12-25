using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The boxes of an ISO base media file, which a HEIF is.</summary>
internal static class IsoBox
{
    private const int typeLength = 4;
    private const int boxHeader = 8;
    private const int largeBoxHeader = 16;
    private const int versionAndFlags = 4;

    /// <summary>Takes the first box off <paramref name="boxes"/>; false when no whole box is left.</summary>
    /// <param name="boxes">The boxes, left at the one after.</param>
    /// <param name="type">The four characters of the box's type.</param>
    /// <param name="content">What the box holds after its header.</param>
    public static bool TryTake(ref ReadOnlySpan<byte> boxes, out ReadOnlySpan<byte> type, out ReadOnlySpan<byte> content)
    {
        type = content = default;
        if (!BinaryPrimitives.TryReadUInt32BigEndian(boxes, out var compactSize))
            return false;
        var (header, size) = Extent(boxes, compactSize);
        if (size < (ulong)header || size > (ulong)boxes.Length)
            return false;

        type = boxes[typeLength..boxHeader];
        content = boxes[header..(int)size];
        boxes = boxes[(int)size..];
        return true;
    }

    /// <summary>What a box holds after its version and flags.</summary>
    /// <param name="content">The box's content.</param>
    public static ReadOnlySpan<byte> AfterVersion(ReadOnlySpan<byte> content) => content[Math.Min(versionAndFlags, content.Length)..];

    private static (int Header, ulong Size) Extent(ReadOnlySpan<byte> box, uint compactSize) => compactSize switch
    {
        0 => (boxHeader, (ulong)box.Length),
        1 when BinaryPrimitives.TryReadUInt64BigEndian(box[Math.Min(boxHeader, box.Length)..], out var size) => (largeBoxHeader, size),
        _ => (boxHeader, compactSize),
    };
}
