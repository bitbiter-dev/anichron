using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>A part of a picture its decoder holds whole, such as a tile or strip of a TIFF.</summary>
/// <param name="Pixels">Its pixels as held; a TIFF's tile is at least as wide as the picture.</param>
/// <param name="Bytes">What they take at the file's own sample size.</param>
internal readonly record struct HeldBlock(ulong Pixels, UInt128 Bytes);

/// <summary>What the directory of a TIFF's first picture says of its tiles and strips: what the decoder must hold, and where the tiles' data ends.</summary>
internal static class TiffDirectory
{
    /// <summary>The samples per pixel of a CMYK picture with alpha.</summary>
    internal const uint SampleLimit = 5;

    /// <summary>The most bytes a tile or strip may take: what a picture of the whole pixel budget takes at 8 bits per sample.</summary>
    internal const ulong ByteBudget = MagickImageDecoder.PixelBudget * SampleLimit;

    internal const int EntryLength = 12;

    private const uint separatePlanes = 2;
    private const ushort imageWidth = 256;
    private const ushort imageLength = 257;
    private const ushort bitsPerSample = 258;
    private const ushort stripOffsets = 273;
    private const ushort orientation = 274;
    private const ushort samplesPerPixel = 277;
    private const ushort rowsPerStrip = 278;
    private const ushort stripByteCounts = 279;
    private const ushort planarConfiguration = 284;
    private const ushort tileWidth = 322;
    private const ushort tileLength = 323;
    private const ushort tileOffsets = 324;
    private const ushort tileByteCounts = 325;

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

        var bytes = LargestBlock(tiff).Bytes;
        if (bytes > ByteBudget)
            throw new UnreadableImageException($"A tile or strip of the TIFF takes {bytes} bytes, more than the {ByteBudget} the Worker decodes.");
        return (ulong)(Largest(tiff, tileWidth) ?? 0) * (Largest(tiff, tileLength) ?? 0);
    }

    /// <summary>The largest tile or strip of the picture.</summary>
    /// <param name="tiff">The whole file.</param>
    public static HeldBlock LargestBlock(ReadOnlySpan<byte> tiff)
    {
        var width = Largest(tiff, tileWidth);
        var length = Largest(tiff, tileLength);
        var isTiled = width is not null || length is not null;
        var pixels = isTiled ? TileRowPixels(tiff, width ?? 0, length ?? 0) : StripPixels(tiff);
        var bytesPerSample = ((Largest(tiff, bitsPerSample, SampleLimit) ?? 1) + 7ul) / 8;
        return new(pixels, (UInt128)pixels * (Largest(tiff, samplesPerPixel) ?? 1) * bytesPerSample);
    }

    /// <summary>The orientation the first directory gives; null when it gives none or the bytes are no TIFF.</summary>
    /// <param name="tiff">The whole file, or an EXIF block without its header.</param>
    public static uint? Orientation(ReadOnlySpan<byte> tiff) => IsTiff(tiff) ? Largest(tiff, orientation) : null;

    public static bool IsTiff(ReadOnlySpan<byte> file) => file is [(byte)'I', (byte)'I', 0x2A, 0x00, ..] or [(byte)'M', (byte)'M', 0x00, 0x2A, ..];

    /// <summary>Where the tile data that reaches furthest ends; 0 when the picture has no tiles.</summary>
    /// <param name="tiff">The whole file.</param>
    public static UInt128 TilesEnd(ReadOnlySpan<byte> tiff)
    {
        if (FirstEntry(tiff, tileWidth).IsEmpty && FirstEntry(tiff, tileLength).IsEmpty)
            return 0;

        var bigEndian = IsBigEndian(tiff);
        var offsets = TileNumbers(tiff, tileOffsets, stripOffsets, out var offsetSize);
        var byteCounts = TileNumbers(tiff, tileByteCounts, stripByteCounts, out var byteCountSize);
        UInt128 end = 0;
        for (var left = TileCount(tiff); left > 0 && !offsets.IsEmpty; left--)
        {
            end = UInt128.Max(end, (UInt128)Number(offsets, offsetSize, bigEndian) + Number(byteCounts, byteCountSize, bigEndian));
            offsets = From(offsets, offsetSize);
            byteCounts = From(byteCounts, byteCountSize);
        }

        return end;
    }

    /// <summary>The tiles the picture has; libtiff ignores any its directory lists after them.</summary>
    /// <param name="tiff">The whole file.</param>
    private static UInt128 TileCount(ReadOnlySpan<byte> tiff)
    {
        var planes = Largest(tiff, planarConfiguration) == separatePlanes ? Largest(tiff, samplesPerPixel) ?? 1 : 1;
        return (UInt128)TilesAlong(tiff, imageWidth, tileWidth) * TilesAlong(tiff, imageLength, tileLength) * planes;
    }

    private static ulong TilesAlong(ReadOnlySpan<byte> tiff, ushort pictureSide, ushort tileSide)
    {
        var tile = Largest(tiff, tileSide) ?? 1;
        return ((Largest(tiff, pictureSide) ?? uint.MaxValue) + (ulong)tile - 1) / tile;
    }

    /// <summary>The numbers a tag has for each tile, under the strips' tag when the tiles' is missing, as libtiff reads both.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <param name="tileTag">The tiles' tag.</param>
    /// <param name="stripTag">The strips' tag.</param>
    /// <param name="size">The bytes of each number.</param>
    private static ReadOnlySpan<byte> TileNumbers(ReadOnlySpan<byte> tiff, ushort tileTag, ushort stripTag, out uint size)
    {
        var bigEndian = IsBigEndian(tiff);
        var entry = FirstEntry(tiff, tileTag);
        if (entry.IsEmpty)
            entry = FirstEntry(tiff, stripTag);

        size = SizeOf(entry, bigEndian);
        var values = Values(tiff, entry, size, bigEndian);
        return values[..(int)Math.Min((ulong)UInt32(From(entry, 4), bigEndian) * size, (ulong)values.Length)];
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
        var entries = Entries(tiff);
        uint? largest = null;
        while (TryTake(ref entries, wanted, bigEndian, out var entry))
            largest = Math.Max(largest ?? 0, LargestValue(tiff, entry, valueLimit, bigEndian));

        return largest;
    }

    private static uint LargestValue(ReadOnlySpan<byte> tiff, ReadOnlySpan<byte> entry, uint valueLimit, bool bigEndian)
    {
        var count = UInt32(entry[4..], bigEndian);
        var size = SizeOf(entry, bigEndian);
        if (size is not (sizeof(byte) or sizeof(ushort) or sizeof(uint)) || count == 0 || count > valueLimit)
            return uint.MaxValue;

        var values = Values(tiff, entry, size, bigEndian);
        var largest = 0u;
        for (var left = count; left > 0; left--)
        {
            var value = (uint)Number(values, size, bigEndian);
            if (value == 0)
                return uint.MaxValue;
            largest = Math.Max(largest, value);
            values = From(values, size);
        }

        return largest;
    }

    internal static bool IsBigEndian(ReadOnlySpan<byte> tiff) => tiff[0] == (byte)'M';

    /// <summary>The entries of the first directory, without one the file ends inside.</summary>
    /// <param name="tiff">The whole file.</param>
    private static ReadOnlySpan<byte> Entries(ReadOnlySpan<byte> tiff)
    {
        var bigEndian = IsBigEndian(tiff);
        var directory = From(tiff, UInt32(From(tiff, 4), bigEndian));
        var entries = From(directory, 2);
        return entries[..(Math.Min(UInt16(directory, bigEndian), entries.Length / EntryLength) * EntryLength)];
    }

    /// <summary>The first entry of a tag, the one libtiff reads; empty when the directory has no such tag.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <param name="wanted">The tag.</param>
    private static ReadOnlySpan<byte> FirstEntry(ReadOnlySpan<byte> tiff, ushort wanted)
    {
        var entries = Entries(tiff);
        TryTake(ref entries, wanted, IsBigEndian(tiff), out var entry);
        return entry;
    }

    private static bool TryTake(scoped ref ReadOnlySpan<byte> entries, ushort wanted, bool bigEndian, out ReadOnlySpan<byte> entry)
    {
        while (!entries.IsEmpty)
        {
            entry = entries[..EntryLength];
            entries = entries[EntryLength..];
            if (UInt16(entry, bigEndian) == wanted)
                return true;
        }

        entry = default;
        return false;
    }

    /// <summary>The bytes of each of an entry's values; 0 for a type that holds no offset, count or size.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="bigEndian">The byte order.</param>
    private static uint SizeOf(ReadOnlySpan<byte> entry, bool bigEndian)
        => UInt16(From(entry, 2), bigEndian) switch
        {
            1 => sizeof(byte),
            3 => sizeof(ushort),
            4 => sizeof(uint),
            16 => sizeof(ulong),
            _ => 0,
        };

    /// <summary>The bytes from an entry's first value on: in the entry when all of them fit there, else where it points.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="size">The bytes of each value.</param>
    /// <param name="bigEndian">The byte order.</param>
    private static ReadOnlySpan<byte> Values(ReadOnlySpan<byte> tiff, ReadOnlySpan<byte> entry, uint size, bool bigEndian)
    {
        var values = From(entry, 8);
        return (ulong)UInt32(From(entry, 4), bigEndian) * size > sizeof(uint) ? From(tiff, UInt32(values, bigEndian)) : values;
    }

    private static ulong Number(ReadOnlySpan<byte> bytes, uint size, bool bigEndian)
        => size switch
        {
            sizeof(byte) => bytes.IsEmpty ? 0u : bytes[0],
            sizeof(ushort) => UInt16(bytes, bigEndian),
            sizeof(uint) => UInt32(bytes, bigEndian),
            _ => UInt64(bytes, bigEndian),
        };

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

    private static ulong UInt64(ReadOnlySpan<byte> bytes, bool bigEndian)
    {
        _ = BinaryPrimitives.TryReadUInt64LittleEndian(bytes, out var value);
        return bigEndian ? BinaryPrimitives.ReverseEndianness(value) : value;
    }
}
