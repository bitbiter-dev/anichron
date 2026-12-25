using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>What the directory of a TIFF's first picture makes its decoder hold beyond the picture's own size.</summary>
internal static class TiffDirectory
{
    /// <summary>The samples per pixel of a CMYK picture with alpha.</summary>
    internal const uint SampleLimit = 5;

    private const int entryLength = 12;
    private const ushort samplesPerPixel = 277;
    private const ushort tileWidth = 322;
    private const ushort tileLength = 323;

    /// <summary>The pixels of a tile, each decoded whole however small the picture is; 0 when it has none.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <exception cref="UnreadableImageException">A pixel has more samples than <see cref="SampleLimit"/>.</exception>
    public static ulong TilePixels(ReadOnlySpan<byte> tiff)
    {
        var samples = Largest(tiff, samplesPerPixel);
        if (samples > SampleLimit)
            throw new UnreadableImageException($"The TIFF has {samples} samples per pixel, more than the {SampleLimit} the Worker decodes.");

        return (ulong)Largest(tiff, tileWidth) * Largest(tiff, tileLength);
    }

    private static uint Largest(ReadOnlySpan<byte> tiff, ushort wanted)
    {
        var bigEndian = tiff[0] == (byte)'M';
        var directory = From(tiff, UInt32(From(tiff, 4), bigEndian));
        var entries = From(directory, 2);
        var largest = 0u;
        for (var left = UInt16(directory, bigEndian); left > 0 && entries.Length >= entryLength; left--)
        {
            if (UInt16(entries, bigEndian) == wanted)
                largest = Math.Max(largest, Value(entries, bigEndian));
            entries = entries[entryLength..];
        }

        return largest;
    }

    // A type the format does not allow here counts as the largest value.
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
