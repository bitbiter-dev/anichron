namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

internal static class TiffFiles
{
    public const ushort Width = 256;
    public const ushort Length = 257;
    public const ushort Bits = 258;
    public const ushort Compression = 259;
    public const ushort Photometric = 262;
    public const ushort StripOffsets = 273;
    public const ushort Samples = 277;
    public const ushort RowsPerStrip = 278;
    public const ushort StripByteCounts = 279;
    public const ushort PlanarConfiguration = 284;
    public const ushort TileWidth = 322;
    public const ushort TileLength = 323;
    public const ushort TileOffsets = 324;
    public const ushort TileByteCounts = 325;
    public const ushort JpegStream = 513;
    public const ushort JpegStreamLength = 514;

    public const ushort OneByte = 1;
    public const ushort Ascii = 2;
    public const ushort Short = 3;
    public const ushort Long = 4;
    public const ushort SignedByte = 6;
    public const ushort SignedShort = 8;
    public const ushort SignedLong = 9;
    public const ushort DirectoryOffset = 13;
    public const ushort Long8 = 16;
    public const ushort SignedLong8 = 17;
    public const ushort DirectoryOffset8 = 18;

    internal sealed record Entry(ushort Tag, ushort Type, params uint[] Values);

    /// <summary>A TIFF whose directory comes first, then the values that do not fit in it.</summary>
    /// <param name="bigEndian">The byte order.</param>
    /// <param name="entries">The directory.</param>
    public static byte[] Tiff(bool bigEndian, params Entry[] entries)
    {
        byte[] Number(uint value, int size)
        {
            var bytes = BitConverter.GetBytes((ulong)value)[..size];
            return bigEndian ? [.. bytes.Reverse()] : bytes;
        }

        List<byte> directory = [.. bigEndian ? "MM"u8 : "II"u8, .. Number(42, 2), .. Number(8, 4), .. Number((uint)entries.Length, 2)];
        List<byte> after = [];
        foreach (var entry in entries)
        {
            var size = entry.Type switch { OneByte or Ascii or SignedByte => 1, Short or SignedShort => 2, Long8 or SignedLong8 or DirectoryOffset8 => 8, _ => 4 };
            byte[] values = [.. entry.Values.SelectMany(value => Number(value, size))];
            directory.AddRange([.. Number(entry.Tag, 2), .. Number(entry.Type, 2), .. Number((uint)entry.Values.Length, 4)]);
            if (values.Length > 4)
            {
                directory.AddRange(Number((uint)(14 + (12 * entries.Length) + after.Count), 4));
                after.AddRange(values);
            }
            else
            {
                directory.AddRange([.. values, .. Enumerable.Repeat((byte)0xFF, 4 - values.Length)]);
            }
        }

        return [.. directory, .. Number(0, 4), .. after];
    }

    /// <summary>The bytes of picture data in <see cref="Tiled"/> and <see cref="InStrips"/>.</summary>
    public const int PictureBytes = 512;

    /// <summary>A light grey 32x16 picture in two uncompressed 16x16 tiles of 256 bytes, its data last.</summary>
    /// <param name="bigEndian">The byte order.</param>
    /// <param name="type">The type of the tiles' offsets and byte counts.</param>
    /// <param name="offsets">The tag of the offsets.</param>
    /// <param name="counts">The tag of the byte counts.</param>
    public static byte[] Tiled(bool bigEndian = false, ushort type = Long, ushort offsets = TileOffsets, ushort counts = TileByteCounts)
        => Grey(bigEndian, start =>
        [
            new(offsets, type, start, start + 256),
            new(counts, type, 256, 256),
            new(TileWidth, Short, 16),
            new(TileLength, Short, 16),
        ]);

    /// <summary>The picture of <see cref="Tiled"/> whose lists name a third tile, far past the end of the file.</summary>
    public static byte[] TiledWithASurplusTile()
        => Grey(false, start =>
        [
            new(TileOffsets, Long, start, start + 256, 0xFFFFFFF0),
            new(TileByteCounts, Long, 256, 256, 256),
            new(TileWidth, Short, 16),
            new(TileLength, Short, 16),
        ]);

    /// <summary>The picture of <see cref="Tiled"/> in uncompressed strips, its data last.</summary>
    /// <param name="bigEndian">The byte order.</param>
    /// <param name="counts">The strips' byte counts.</param>
    public static byte[] InStrips(bool bigEndian, params uint[] counts)
        => Grey(bigEndian, start =>
        [
            new(StripOffsets, Long, [.. counts.Select((_, strip) => start + (uint)(strip * PictureBytes / counts.Length))]),
            new(RowsPerStrip, Short, (uint)(16 / counts.Length)),
            new(StripByteCounts, Long, counts),
        ]);

    private static byte[] Grey(bool bigEndian, Func<uint, Entry[]> layout)
        => WithData(bigEndian, [.. Enumerable.Repeat((byte)200, PictureBytes)], start =>
        [
            .. ((Entry[])
            [
                new(Width, Short, 32), new(Length, Short, 16), new(Bits, Short, 8), new(Compression, Short, 1), new(Photometric, Short, 1),
                new(Samples, Short, 1), .. layout(start),
            ]).OrderBy(entry => entry.Tag),
        ]);

    /// <summary>A TIFF with its picture data last.</summary>
    /// <param name="bigEndian">The byte order.</param>
    /// <param name="data">The data.</param>
    /// <param name="directory">The directory, given where the data starts.</param>
    public static byte[] WithData(bool bigEndian, byte[] data, Func<uint, Entry[]> directory)
        => [.. Tiff(bigEndian, directory((uint)Tiff(bigEndian, directory(0)).Length)), .. data];
}
