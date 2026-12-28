using MetadataExtractor.IO;
using System.Text;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>An item of a HEIF as its <c>infe</c> box declares it.</summary>
/// <param name="Id">The item's id.</param>
/// <param name="Type">The four characters of its type.</param>
internal sealed record HeifItemEntry(uint Id, string Type)
{
    private const int typeLength = 4;
    private const int flagsLength = 3;

    /// <summary>Reads an <c>infe</c> box; null for a version that names no type.</summary>
    /// <param name="reader">The box's content.</param>
    public static HeifItemEntry? Read(SequentialReader reader)
    {
        var version = reader.GetByte();
        reader.Skip(flagsLength);
        if (version < 2)
            return null;
        var id = version == 2 ? reader.GetUInt16() : reader.GetUInt32();
        reader.Skip(sizeof(ushort));
        return new(id, reader.GetString(typeLength, Encoding.ASCII));
    }
}

/// <summary>The items a HEIF's <c>iinf</c> boxes list.</summary>
internal static class HeifItemList
{
    /// <summary>Reads every item; null for one whose <c>infe</c> box names no type.</summary>
    /// <param name="meta">What the <c>meta</c> box holds after its version.</param>
    /// <exception cref="UnreadableImageException">There are more than <see cref="HeifCanvasSize.ItemLimit"/>.</exception>
    /// <exception cref="IOException">An entry ends early.</exception>
    public static List<HeifItemEntry?> Read(ReadOnlySpan<byte> meta)
    {
        var items = new List<HeifItemEntry?>();
        var left = (long)HeifCanvasSize.ItemLimit;
        foreach (var list in IsoBox.Named(meta, "iinf"u8))
        {
            var reader = new SequentialByteArrayReader(list);
            var countSize = reader.GetByte() == 0 ? 2 : 4;
            reader.Skip(3);
            var declared = countSize == 2 ? reader.GetUInt16() : reader.GetUInt32();
            var entries = IsoBox.Named(list.AsSpan(4 + countSize), "infe"u8);
            left -= Math.Max(declared, entries.Count);
            if (left < 0)
                throw HeifCanvasSize.TooManyItems();

            items.AddRange(entries.Select(entry => HeifItemEntry.Read(new SequentialByteArrayReader(entry))));
        }

        return items;
    }
}

/// <summary>How an <c>iloc</c> box writes where each item's data is.</summary>
/// <param name="Version">The box's version.</param>
/// <param name="OffsetSize">The bytes of an extent's offset.</param>
/// <param name="LengthSize">The bytes of an extent's length.</param>
/// <param name="BaseSize">The bytes of an item's base offset.</param>
/// <param name="IndexSize">The bytes of an extent's index.</param>
internal readonly record struct HeifLocationLayout(int Version, int OffsetSize, int LengthSize, int BaseSize, int IndexSize)
{
    private const int flagsLength = 3;

    public int ExtentLength => IndexSize + OffsetSize + LengthSize;

    public static HeifLocationLayout Read(SequentialReader reader)
    {
        var version = reader.GetByte();
        reader.Skip(flagsLength);
        var (offset, length) = Math.DivRem(reader.GetByte(), (byte)16);
        var (start, index) = Math.DivRem(reader.GetByte(), (byte)16);
        return new(version, offset, length, start, version == 0 ? 0 : index);
    }

    public uint ReadItemNumber(SequentialReader reader) => Version < 2 ? reader.GetUInt16() : reader.GetUInt32();

    public int ReadConstructionMethod(SequentialReader reader) => Version == 0 ? 0 : reader.GetUInt16() & 15;

    /// <summary>Reads an offset or a length.</summary>
    /// <param name="reader">The box's content, at the number.</param>
    /// <param name="size">The bytes it takes.</param>
    /// <exception cref="IOException">No such number takes that many bytes.</exception>
    public static ulong ReadSized(SequentialReader reader, int size) => size switch
    {
        0 => 0,
        4 => reader.GetUInt32(),
        8 => reader.GetUInt64(),
        _ => throw new IOException("A HEIF gives its items' places in numbers of neither 4 nor 8 bytes."),
    };
}
