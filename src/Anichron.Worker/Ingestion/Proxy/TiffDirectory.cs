using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>A part of a picture its decoder holds whole, such as a tile or strip of a TIFF.</summary>
/// <param name="Pixels">Its pixels as held; a TIFF's tile is at least as wide as the picture.</param>
/// <param name="Bytes">What they take at the file's own sample size.</param>
internal readonly record struct HeldBlock(ulong Pixels, UInt128 Bytes);

/// <summary>Where a TIFF's strips or tiles are, in the order the directory lists them.</summary>
/// <param name="offsets">Their offsets.</param>
/// <param name="offsetSize">The bytes of each offset.</param>
/// <param name="lengths">Their lengths.</param>
/// <param name="lengthSize">The bytes of each length.</param>
/// <param name="bigEndian">The byte order.</param>
internal ref struct TiffBlocks(ReadOnlySpan<byte> offsets, uint offsetSize, ReadOnlySpan<byte> lengths, uint lengthSize, bool bigEndian)
{
    private ReadOnlySpan<byte> offsets = offsets;
    private ReadOnlySpan<byte> lengths = lengths;

    /// <summary>Takes the next strip or tile; false when none is left.</summary>
    /// <param name="offset">Where it starts.</param>
    /// <param name="length">Its bytes; 0 when the directory gives none.</param>
    public bool TryTake(out ulong offset, out ulong length)
    {
        offset = TiffDirectory.Number(offsets, offsetSize, bigEndian);
        length = TiffDirectory.Number(lengths, lengthSize, bigEndian);
        var isTaken = !offsets.IsEmpty;
        offsets = TiffDirectory.From(offsets, offsetSize);
        lengths = TiffDirectory.From(lengths, lengthSize);
        return isTaken;
    }
}

/// <summary>What the directory of a TIFF's first picture says of its tiles and strips: what the decoder must hold, what comes out of the tiles, and where their data ends.</summary>
internal static class TiffDirectory
{
    /// <summary>The samples per pixel of a CMYK picture with alpha.</summary>
    internal const uint SampleLimit = 5;

    /// <summary>The most bytes a tile or strip may take: what a picture of the whole pixel budget takes at 8 bits per sample.</summary>
    internal const ulong ByteBudget = MagickImageDecoder.PixelBudget * SampleLimit;

    internal const int EntryLength = 12;

    internal const ushort Compression = 259;
    internal const ushort SamplesPerPixel = 277;
    internal const ushort PlanarConfiguration = 284;
    internal const ushort JpegStream = 513;
    internal const ushort JpegStreamLength = 514;

    internal const uint SeparatePlanes = 2;
    internal const ulong OldStyleJpeg = 6;

    /// <summary>The samples libtiff takes an old-style JPEG to have when its directory does not say.</summary>
    internal const uint OldStyleSamples = 3;

    private const ushort imageWidth = 256;
    private const ushort imageLength = 257;
    private const ushort bitsPerSample = 258;
    private const ushort stripOffsets = 273;
    private const ushort orientation = 274;
    private const ushort rowsPerStrip = 278;
    private const ushort stripByteCounts = 279;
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
        var samples = Largest(tiff, SamplesPerPixel) ?? 1;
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
        var pixels = IsTiled(tiff) ? TileRowPixels(tiff, width ?? 0, length ?? 0) : StripPixels(tiff);
        return new(pixels, pixels * BytesPerPixel(tiff));
    }

    /// <summary>The bytes of a pixel, each sample rounded up to whole ones.</summary>
    /// <param name="tiff">The whole file.</param>
    private static UInt128 BytesPerPixel(ReadOnlySpan<byte> tiff)
        => (UInt128)(Largest(tiff, SamplesPerPixel) ?? DefaultSamples(tiff)) * (((Largest(tiff, bitsPerSample, SampleLimit) ?? 1) + 7ul) / 8);

    private static uint DefaultSamples(ReadOnlySpan<byte> tiff) => First(tiff, Compression) == OldStyleJpeg ? OldStyleSamples : 1;

    /// <summary>
    /// The bytes that come out of all tiles of the picture, each decoded whole however little of it the picture covers; 0 when it has none.
    /// Separate planes have a tile for each sample, so they come to the same.
    /// </summary>
    /// <param name="tiff">The whole file.</param>
    public static UInt128 DecodedTileBytes(ReadOnlySpan<byte> tiff)
    {
        if (!IsTiled(tiff))
            return 0;

        var (count, pixels) = BlocksOfAPlane(tiff);
        return count * pixels * BytesPerPixel(tiff);
    }

    /// <summary>The orientation the first directory gives; null when it gives none or the bytes are no TIFF.</summary>
    /// <param name="tiff">The whole file, or an EXIF block without its header.</param>
    public static uint? Orientation(ReadOnlySpan<byte> tiff) => IsTiff(tiff) ? Largest(tiff, orientation) : null;

    public static bool IsTiff(ReadOnlySpan<byte> file) => file is [(byte)'I', (byte)'I', 0x2A, 0x00, ..] or [(byte)'M', (byte)'M', 0x00, 0x2A, ..];

    /// <summary>Where the tile data that reaches furthest ends; 0 when the picture has no tiles.</summary>
    /// <param name="tiff">The whole file.</param>
    public static UInt128 TilesEnd(ReadOnlySpan<byte> tiff)
    {
        if (!IsTiled(tiff))
            return 0;

        var blocks = Blocks(tiff);
        UInt128 end = 0;
        for (var left = TileCount(tiff); left > 0 && blocks.TryTake(out var offset, out var length); left--)
            end = UInt128.Max(end, (UInt128)offset + length);

        return end;
    }

    private static bool IsTiled(ReadOnlySpan<byte> tiff) => !FirstEntry(tiff, tileWidth).IsEmpty || !FirstEntry(tiff, tileLength).IsEmpty;

    /// <summary>The tiles the picture has; libtiff ignores any its directory lists after them.</summary>
    /// <param name="tiff">The whole file.</param>
    private static UInt128 TileCount(ReadOnlySpan<byte> tiff)
    {
        var planes = Largest(tiff, PlanarConfiguration) == SeparatePlanes ? Largest(tiff, SamplesPerPixel) ?? 1 : 1;
        return (UInt128)TilesAlong(tiff, imageWidth, tileWidth) * TilesAlong(tiff, imageLength, tileLength) * planes;
    }

    private static ulong TilesAlong(ReadOnlySpan<byte> tiff, ushort pictureSide, ushort tileSide)
    {
        var tile = Largest(tiff, tileSide) ?? 1;
        return ((Largest(tiff, pictureSide) ?? uint.MaxValue) + (ulong)tile - 1) / tile;
    }

    /// <summary>The strips or tiles the directory lists, any it has too many included.</summary>
    /// <param name="tiff">The whole file.</param>
    public static TiffBlocks Blocks(ReadOnlySpan<byte> tiff)
    {
        var offsets = BlockNumbers(tiff, tileOffsets, stripOffsets, out var offsetSize);
        var lengths = BlockNumbers(tiff, tileByteCounts, stripByteCounts, out var lengthSize);
        return new(offsets, offsetSize, lengths, lengthSize, IsBigEndian(tiff));
    }

    /// <summary>How many strips or tiles each plane of the picture has, and the pixels of each.</summary>
    /// <param name="tiff">The whole file.</param>
    public static (UInt128 Count, UInt128 Pixels) BlocksOfAPlane(ReadOnlySpan<byte> tiff)
    {
        var width = First(tiff, imageWidth) ?? 0;
        var length = First(tiff, imageLength) ?? 0;
        var blockWidth = First(tiff, tileWidth) ?? width;
        var blockLength = First(tiff, tileLength) ?? Math.Min(First(tiff, rowsPerStrip) ?? length, length);
        return (BlocksAlong(width, blockWidth) * BlocksAlong(length, blockLength), (UInt128)blockWidth * blockLength);
    }

    /// <summary>Whether the strips' tags hold one offset and one length.</summary>
    /// <param name="tiff">The whole file.</param>
    public static bool ListsOneStrip(ReadOnlySpan<byte> tiff) => ValueCount(tiff, stripOffsets) == 1 && ValueCount(tiff, stripByteCounts) == 1;

    private static uint ValueCount(ReadOnlySpan<byte> tiff, ushort wanted) => UInt32(From(FirstEntry(tiff, wanted), 4), IsBigEndian(tiff));

    private static UInt128 BlocksAlong(ulong pictureSide, ulong blockSide)
        => blockSide == 0 ? 0 : ((UInt128)pictureSide + blockSide - 1) / blockSide;

    /// <summary>The first value of a tag's first entry, the one libtiff reads; null when the directory has no such tag.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <param name="wanted">The tag.</param>
    public static ulong? First(ReadOnlySpan<byte> tiff, ushort wanted)
    {
        var entry = FirstEntry(tiff, wanted);
        if (entry.IsEmpty)
            return null;

        var bigEndian = IsBigEndian(tiff);
        var size = SizeOf(entry, bigEndian);
        return Number(Values(tiff, entry, size, bigEndian), size, bigEndian);
    }

    /// <summary>The numbers a tag has for each strip or tile. The strips' tag and the tiles' mean the same to libtiff, and the later one counts.</summary>
    /// <param name="tiff">The whole file.</param>
    /// <param name="tileTag">The tiles' tag.</param>
    /// <param name="stripTag">The strips' tag.</param>
    /// <param name="size">The bytes of each number.</param>
    private static ReadOnlySpan<byte> BlockNumbers(ReadOnlySpan<byte> tiff, ushort tileTag, ushort stripTag, out uint size)
    {
        var bigEndian = IsBigEndian(tiff);
        var entries = Entries(tiff);
        var after = Math.Min(BytesAfter(entries, tileTag, bigEndian), BytesAfter(entries, stripTag, bigEndian));
        var entry = after == int.MaxValue ? default : entries[^(after + EntryLength)..];

        size = SizeOf(entry, bigEndian);
        var values = Values(tiff, entry, size, bigEndian);
        return values[..(int)Math.Min((ulong)UInt32(From(entry, 4), bigEndian) * size, (ulong)values.Length)];
    }

    /// <summary>The bytes of the entries after a tag's first; the largest number when there is no such tag.</summary>
    /// <param name="entries">The directory's entries.</param>
    /// <param name="wanted">The tag.</param>
    /// <param name="bigEndian">The byte order.</param>
    private static int BytesAfter(ReadOnlySpan<byte> entries, ushort wanted, bool bigEndian)
        => TryTake(ref entries, wanted, bigEndian, out _) ? entries.Length : int.MaxValue;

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

    /// <summary>The bytes of each of an entry's values, signed ones and directory offsets included, which libtiff reads too; 0 for a type that holds no offset, count or size.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="bigEndian">The byte order.</param>
    private static uint SizeOf(ReadOnlySpan<byte> entry, bool bigEndian)
        => UInt16(From(entry, 2), bigEndian) switch
        {
            1 or 6 => sizeof(byte),
            3 or 8 => sizeof(ushort),
            4 or 9 or 13 => sizeof(uint),
            16 or 17 or 18 => sizeof(ulong),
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

    internal static ulong Number(ReadOnlySpan<byte> bytes, uint size, bool bigEndian)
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
