using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The size of a TIFF's tiles, each decoded whole however small the picture is.</summary>
internal static class TiffTileSize
{
    private const int entryLength = 12;
    private const ushort tileWidth = 322;
    private const ushort tileLength = 323;

    /// <summary>The pixels of a tile of the first picture; 0 when it has none.</summary>
    /// <param name="tiff">The whole file.</param>
    public static ulong Pixels(ReadOnlySpan<byte> tiff)
    {
        var bigEndian = tiff[0] == (byte)'M';
        var directory = From(tiff, UInt32(From(tiff, 4), bigEndian));
        var entries = From(directory, 2);
        var (width, length) = (0u, 0u);
        for (var left = UInt16(directory, bigEndian); left > 0 && entries.Length >= entryLength; left--)
        {
            var tag = UInt16(entries, bigEndian);
            if (tag == tileWidth)
                width = Math.Max(width, Value(entries, bigEndian));
            else if (tag == tileLength)
                length = Math.Max(length, Value(entries, bigEndian));
            entries = entries[entryLength..];
        }

        return (ulong)width * length;
    }

    // A type the format does not allow here counts as the largest size.
    private static uint Value(ReadOnlySpan<byte> entry, bool bigEndian) => UInt16(entry[2..], bigEndian) switch
    {
        3 => UInt16(entry[8..], bigEndian),
        4 => UInt32(entry[8..], bigEndian),
        _ => uint.MaxValue,
    };

    private static ReadOnlySpan<byte> From(ReadOnlySpan<byte> bytes, uint offset)
        => bytes[(int)Math.Min(offset, (uint)bytes.Length)..];

    private static ushort UInt16(ReadOnlySpan<byte> bytes, bool bigEndian)
    {
        _ = BinaryPrimitives.TryReadUInt16LittleEndian(bytes, out var value);
        return bigEndian ? BinaryPrimitives.ReverseEndianness(value) : value;
    }

    private static uint UInt32(ReadOnlySpan<byte> bytes, bool bigEndian)
    {
        _ = BinaryPrimitives.TryReadUInt32LittleEndian(bytes, out var value);
        return bigEndian ? BinaryPrimitives.ReverseEndianness(value) : value;
    }
}
