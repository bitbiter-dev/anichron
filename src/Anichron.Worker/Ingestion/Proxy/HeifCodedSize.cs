using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The size a HEIF's images are coded at, which a crop (<c>clap</c>) hides from the size its decoder reports.</summary>
internal static class HeifCodedSize
{
    private const int typeLength = 4;

    /// <summary>The pixels of the largest image any <c>ispe</c> property declares.</summary>
    /// <param name="file">The whole file.</param>
    /// <exception cref="UnreadableImageException">No property declares a size, or a box is smaller than its header.</exception>
    /// <exception cref="IncompleteImageException">A box ends after what holds it.</exception>
    public static ulong LargestPixels(ReadOnlySpan<byte> file)
    {
        var largest = LargestPixels(file, "metaiprpipcoispe"u8);
        return largest > 0 ? largest : throw new UnreadableImageException("The HEIF declares no coded size.");
    }

    private static ulong LargestPixels(ReadOnlySpan<byte> boxes, ReadOnlySpan<byte> path)
    {
        var largest = 0ul;
        while (IsoBox.TryTake(ref boxes, out var type, out var content))
        {
            if (type.SequenceEqual(path[..typeLength]))
                largest = Math.Max(largest, PixelsIn(content, path));
        }

        return largest;
    }

    private static ulong PixelsIn(ReadOnlySpan<byte> content, ReadOnlySpan<byte> path)
    {
        if (path.SequenceEqual("ispe"u8))
            return Declared(IsoBox.AfterVersion(content));
        return LargestPixels(path.StartsWith("meta"u8) ? IsoBox.AfterVersion(content) : content, path[typeLength..]);
    }

    private static ulong Declared(ReadOnlySpan<byte> size)
        => size.Length >= 8
            ? (ulong)BinaryPrimitives.ReadUInt32BigEndian(size) * BinaryPrimitives.ReadUInt32BigEndian(size[4..])
            : 0;
}
