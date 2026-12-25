using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The size a HEIF's images are coded at, which a crop (<c>clap</c>) hides from the size its decoder reports.</summary>
internal static class HeifCodedSize
{
    private const int typeLength = 4;
    private const int boxHeader = 8;
    private const int largeBoxHeader = 16;
    private const int versionAndFlags = 4;

    /// <summary>The pixels of the largest image any <c>ispe</c> property declares; 0 when there is none.</summary>
    /// <param name="file">The whole file.</param>
    public static ulong LargestPixels(ReadOnlySpan<byte> file) => LargestPixels(file, "metaiprpipcoispe"u8);

    private static ulong LargestPixels(ReadOnlySpan<byte> boxes, ReadOnlySpan<byte> path)
    {
        var largest = 0ul;
        while (BinaryPrimitives.TryReadUInt32BigEndian(boxes, out var compactSize))
        {
            var (header, size) = Extent(boxes, compactSize);
            if (size < (ulong)header || size > (ulong)boxes.Length)
                break;

            if (boxes[typeLength..boxHeader].SequenceEqual(path[..typeLength]))
                largest = Math.Max(largest, PixelsIn(boxes[header..(int)size], path));
            boxes = boxes[(int)size..];
        }

        return largest;
    }

    private static (int Header, ulong Size) Extent(ReadOnlySpan<byte> box, uint compactSize) => compactSize switch
    {
        0 => (boxHeader, (ulong)box.Length),
        1 when BinaryPrimitives.TryReadUInt64BigEndian(box[Math.Min(boxHeader, box.Length)..], out var size) => (largeBoxHeader, size),
        _ => (boxHeader, compactSize),
    };

    private static ulong PixelsIn(ReadOnlySpan<byte> content, ReadOnlySpan<byte> path)
    {
        if (path.SequenceEqual("ispe"u8))
            return Declared(content);
        var children = path.StartsWith("meta"u8) ? content[Math.Min(versionAndFlags, content.Length)..] : content;
        return LargestPixels(children, path[typeLength..]);
    }

    private static ulong Declared(ReadOnlySpan<byte> property)
        => property.Length >= versionAndFlags + 8
            ? (ulong)BinaryPrimitives.ReadUInt32BigEndian(property[versionAndFlags..])
              * BinaryPrimitives.ReadUInt32BigEndian(property[(versionAndFlags + 4)..])
            : 0;
}
