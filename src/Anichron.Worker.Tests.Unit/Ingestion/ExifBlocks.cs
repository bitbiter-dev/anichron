using System.Text;

namespace Anichron.Worker.Tests.Unit.Ingestion;

/// <summary>Writes EXIF blocks with nested directories, little-endian.</summary>
internal static class ExifBlocks
{
    public const ushort Make = 271;
    public const ushort Model = 272;
    public const ushort Orientation = 274;
    public const ushort SubIfds = 330;
    public const ushort Xmp = 700;
    public const ushort Iptc = 33723;
    public const ushort Photoshop = 34377;
    public const ushort ExifPointer = 0x8769;
    public const ushort GpsPointer = 0x8825;
    public const ushort DateTimeOriginal = 0x9003;
    public const ushort MakerNote = 0x927C;
    public const ushort LensModel = 0xA434;

    private const ushort bytes = 1;
    private const ushort ascii = 2;
    private const ushort shortType = 3;
    private const ushort longType = 4;
    private const ushort rational = 5;
    private const int inlineLength = 4;

    internal sealed record Field(ushort Tag, ushort Type, uint Count, byte[] Value, Field[]? Children = null);

    public static Field Text(ushort tag, string text) => new(tag, ascii, (uint)text.Length + 1, [.. Encoding.ASCII.GetBytes(text), 0]);

    public static Field Bytes(ushort tag, params byte[] value) => new(tag, bytes, (uint)value.Length, value);

    public static Field Short(ushort tag, ushort value) => new(tag, shortType, 1, BitConverter.GetBytes(value));

    public static Field Rationals(ushort tag, params uint[] whole)
        => new(tag, rational, (uint)whole.Length, [.. whole.SelectMany(value => (byte[])[.. BitConverter.GetBytes(value), .. BitConverter.GetBytes(1)])]);

    public static Field Nested(ushort tag, params Field[] fields) => new(tag, longType, 1, [], fields);

    /// <summary>An EXIF block without its header, which is a whole TIFF too.</summary>
    /// <param name="fields">The fields of its first directory.</param>
    public static byte[] Block(params Field[] fields)
    {
        List<byte> block = [.. "II"u8, 42, 0, 8, 0, 0, 0];
        Write(block, fields);
        return [.. block];
    }

    /// <summary>Apple's maker note, big-endian and with offsets of its own.</summary>
    /// <param name="fields">Its text fields.</param>
    public static byte[] AppleNote(params (ushort Tag, string Text)[] fields)
    {
        List<byte> note = [.. "Apple iOS\0\0\u0001MM"u8, .. IsoBoxes.UInt16(fields.Length)];
        var end = note.Count + (12 * fields.Length) + 4;
        List<byte> values = [];
        foreach (var (tag, text) in fields)
        {
            note.AddRange([.. IsoBoxes.UInt16(tag), .. IsoBoxes.UInt16(ascii), .. IsoBoxes.UInt32((uint)text.Length + 1), .. IsoBoxes.UInt32((uint)(end + values.Count))]);
            values.AddRange([.. Encoding.ASCII.GetBytes(text), 0]);
        }

        return [.. note, 0, 0, 0, 0, .. values];
    }

    public static byte[] Jpeg(params byte[][] segments) => [0xFF, 0xD8, .. segments.SelectMany(segment => segment), 0xFF, 0xD9];

    public static byte[] Segment(byte marker, params byte[] body) => [0xFF, marker, .. IsoBoxes.UInt16(body.Length + 2), .. body];

    public static byte[] ExifSegment(byte[] block) => Segment(0xE1, [.. "Exif\0\0"u8, .. block]);

    private static void Write(List<byte> block, Field[] fields)
    {
        block.AddRange(BitConverter.GetBytes((ushort)fields.Length));
        var entries = block.Count;
        block.AddRange(new byte[(12 * fields.Length) + 4]);
        for (var index = 0; index < fields.Length; index++)
        {
            var field = fields[index];
            var value = field.Value;
            if (field.Children is not null || value.Length > inlineLength)
            {
                var offset = block.Count;
                if (field.Children is { } children)
                    Write(block, children);
                else
                    block.AddRange(value);
                value = BitConverter.GetBytes(offset);
            }

            byte[] entry = [.. BitConverter.GetBytes(field.Tag), .. BitConverter.GetBytes(field.Type), .. BitConverter.GetBytes(field.Count), .. value];
            for (var at = 0; at < entry.Length; at++)
                block[entries + (12 * index) + at] = entry[at];
        }
    }
}
