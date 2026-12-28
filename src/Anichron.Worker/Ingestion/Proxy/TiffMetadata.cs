using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Cuts a TIFF to its first picture, with only the tags its pixels and colours need.</summary>
internal static class TiffMetadata
{
    private const ushort xmp = 700;
    private const ushort photoshop = 34377;

    /// <summary>The file as Magick gets it, and the orientation its metadata gave.</summary>
    /// <param name="tiff">The whole file.</param>
    public static BarePicture Strip(byte[] tiff)
    {
        var bigEndian = TiffDirectory.IsBigEndian(tiff);
        var directory = (int)Math.Min(TiffDirectory.UInt32(TiffDirectory.From(tiff, 4), bigEndian), (uint)tiff.Length);
        var count = TiffDirectory.UInt16(TiffDirectory.From(tiff, (uint)directory), bigEndian);
        var end = directory + 2 + (count * TiffDirectory.EntryLength);
        if (end > tiff.Length)
            return new(tiff);

        var file = (byte[])tiff.Clone();
        var kept = 0;
        ReadOnlySpan<byte> packet = default;
        ReadOnlySpan<byte> resources = default;
        for (var at = directory + 2; at < end; at += TiffDirectory.EntryLength)
        {
            var entry = tiff.AsSpan(at, TiffDirectory.EntryLength);
            var tag = TiffDirectory.UInt16(entry, bigEndian);
            if (tag == xmp)
                packet = Bytes(tiff, entry, bigEndian);
            else if (tag == photoshop)
                resources = Bytes(tiff, entry, bigEndian);
            else if (ShapesThePicture(tag))
                entry.CopyTo(file.AsSpan(directory + 2 + (kept++ * TiffDirectory.EntryLength)));
        }

        WriteUInt16(file.AsSpan(directory), (ushort)kept, bigEndian);
        var keptEnd = directory + 2 + (kept * TiffDirectory.EntryLength);
        file.AsSpan(keptEnd..Math.Min(end + sizeof(uint), file.Length)).Clear();
        return new EmbeddedMetadata { Exif = tiff, Xmp = packet, Photoshop = resources }.Of(file);
    }

    private static ReadOnlySpan<byte> Bytes(ReadOnlySpan<byte> tiff, ReadOnlySpan<byte> entry, bool bigEndian)
    {
        var bytes = TiffDirectory.From(tiff, TiffDirectory.UInt32(entry[8..], bigEndian));
        return bytes[..(int)Math.Min(TiffDirectory.UInt32(entry[4..], bigEndian), (uint)bytes.Length)];
    }

    private static void WriteUInt16(Span<byte> at, ushort value, bool bigEndian)
        => BinaryPrimitives.WriteUInt16LittleEndian(at, bigEndian ? BinaryPrimitives.ReverseEndianness(value) : value);

    private static bool ShapesThePicture(ushort tag) => tag is
        254 or 255 // subfile type
        or (>= 256 and <= 259) // size, bits per sample, compression
        or 262 or 266 // photometric interpretation, fill order
        or 273 or 274 // strip offsets, orientation
        or (>= 277 and <= 284) // samples, strips, value range, resolution, planes
        or (>= 290 and <= 293) or 296 // gray response, fax options, resolution unit
        or (>= 317 and <= 320) // predictor, white point, primaries, colour map
        or (>= 322 and <= 325) // tiles
        or 332 or 334 // inks
        or (>= 338 and <= 341) // extra samples, sample format and range
        or 347 or (>= 512 and <= 521) // JPEG
        or (>= 529 and <= 532) // YCbCr
        or (>= 32995 and <= 32998) // SGI's matte, data type and depths
        or 34675 // ICC profile
        or 37439 or 50674; // SGI LogLuv, LERC
}
