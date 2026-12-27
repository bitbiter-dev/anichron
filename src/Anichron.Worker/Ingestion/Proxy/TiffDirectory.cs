using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>What the directory of a TIFF's first picture makes its decoder hold beyond the picture's own size.</summary>
internal static class TiffDirectory
{
    /// <summary>The samples per pixel of a CMYK picture with alpha.</summary>
    internal const uint SampleLimit = 5;

    /// <summary>The most bytes a tile or strip may take: what a picture of the whole pixel budget takes at 8 bits per sample.</summary>
    internal const ulong ByteBudget = MagickImageDecoder.PixelBudget * SampleLimit;

    internal const int EntryLength = 12;

    private const ushort imageWidth = 256;
    private const ushort imageLength = 257;
    private const ushort bitsPerSample = 258;
    private const ushort orientation = 274;
    private const ushort samplesPerPixel = 277;
    private const ushort rowsPerStrip = 278;
    private const ushort tileWidth = 322;
    private const ushort tileLength = 323;

    /// <summary>The pixels of a tile, each decoded whole however small the picture is; 0 when it has none.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <exception cref="UnreadableImageException">
    /// A pixel has more samples than <see cref="SampleLimit"/>, or a tile or strip takes more than <see cref="ByteBudget"/>.
    /// </exception>
    public static ulong TilePixels(ReadOnlySpan<byte> tiff)
    {
        var samples = Largest(tiff, samplesPerPixel) ?? 1;
        if (samples > SampleLimit)
            throw new UnreadableImageException($"The TIFF has {samples} samples per pixel, more than the {SampleLimit} the Worker decodes.");

        var width = Largest(tiff, tileWidth);
        var length = Largest(tiff, tileLength);
        var isTiled = width is not null || length is not null;
        EnsureWithinByteBudget(tiff, isTiled ? TileRowPixels(tiff, width ?? 0, length ?? 0) : StripPixels(tiff), samples);
        return (ulong)(width ?? 0) * (length ?? 0);
    }

    /// <summary>The orientation the first directory gives; null when it gives none or the bytes are no TIFF.</summary>
    /// <param name="tiff">The whole file, or an EXIF block without its header.</param>
    public static uint? Orientation(ReadOnlySpan<byte> tiff) => IsTiff(tiff) ? Largest(tiff, orientation) : null;

    public static bool IsTiff(ReadOnlySpan<byte> file) => file is [(byte)'I', (byte)'I', 0x2A, 0x00, ..] or [(byte)'M', (byte)'M', 0x00, 0x2A, ..];

    internal static bool IsBigEndian(ReadOnlySpan<byte> tiff) => tiff[0] == (byte)'M';

    private static void EnsureWithinByteBudget(ReadOnlySpan<byte> tiff, ulong pixels, uint samples)
    {
        var bytesPerSample = ((Largest(tiff, bitsPerSample, SampleLimit) ?? 1) + 7ul) / 8;
        var bytes = (UInt128)pixels * samples * bytesPerSample;
        if (bytes > ByteBudget)
            throw new UnreadableImageException($"A tile or strip of the TIFF takes {bytes} bytes, more than the {ByteBudget} the Worker decodes.");
    }

    /// <summary>The pixels of a tile as Magick holds it: at least as wide as the picture.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <param name="width">The tile's width.</param>
    /// <param name="length">The tile's length.</param>
    private static ulong TileRowPixels(ReadOnlySpan<byte> tiff, uint width, uint length)
        => (ulong)Math.Max(width, Largest(tiff, imageWidth) ?? 0) * length;

    private static ulong StripPixels(ReadOnlySpan<byte> tiff)
    {
        var length = Largest(tiff, imageLength) ?? 0;
        return (ulong)(Largest(tiff, imageWidth) ?? 0) * Math.Min(Largest(tiff, rowsPerStrip) ?? length, length);
    }

    /// <summary>The largest value a tag has; null when the directory has no such tag.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <param name="wanted">The tag.</param>
    /// <param name="valueLimit">The most values the tag may have.</param>
    private static uint? Largest(ReadOnlySpan<byte> tiff, ushort wanted, uint valueLimit = 1)
    {
        var bigEndian = IsBigEndian(tiff);
        var directory = From(tiff, UInt32(From(tiff, 4), bigEndian));
        var entries = From(directory, 2);
        uint? largest = null;
        for (var left = UInt16(directory, bigEndian); left > 0 && entries.Length >= EntryLength; left--)
        {
            if (UInt16(entries, bigEndian) == wanted)
                largest = Math.Max(largest ?? 0, LargestValue(tiff, entries, valueLimit, bigEndian));
            entries = entries[EntryLength..];
        }

        return largest;
    }

    private static uint LargestValue(ReadOnlySpan<byte> tiff, ReadOnlySpan<byte> entry, uint valueLimit, bool bigEndian)
    {
        var count = UInt32(entry[4..], bigEndian);
        var size = UInt16(entry[2..], bigEndian) switch
        {
            3 => sizeof(ushort),
            4 => sizeof(uint),
            _ => 0,
        };
        if (size == 0 || count == 0 || count > valueLimit)
            return uint.MaxValue;

        var values = entry[8..];
        if (count * size > sizeof(uint))
            values = From(tiff, UInt32(values, bigEndian));

        var largest = 0u;
        for (var index = 0; index < count; index++)
        {
            var at = From(values, (uint)(index * size));
            var value = size == sizeof(ushort) ? UInt16(at, bigEndian) : UInt32(at, bigEndian);
            if (value == 0)
                return uint.MaxValue;
            largest = Math.Max(largest, value);
        }

        return largest;
    }

    internal static ReadOnlySpan<byte> From(ReadOnlySpan<byte> bytes, uint offset)
        => bytes[(int)Math.Min(offset, (uint)bytes.Length)..];

    internal static ushort UInt16(ReadOnlySpan<byte> bytes, bool bigEndian)
    {
        _ = BinaryPrimitives.TryReadUInt16LittleEndian(bytes, out var value);
        return bigEndian ? BinaryPrimitives.ReverseEndianness(value) : value;
    }

    internal static uint UInt32(ReadOnlySpan<byte> bytes, bool bigEndian)
    {
        _ = BinaryPrimitives.TryReadUInt32LittleEndian(bytes, out var value);
        return bigEndian ? BinaryPrimitives.ReverseEndianness(value) : value;
    }
}
