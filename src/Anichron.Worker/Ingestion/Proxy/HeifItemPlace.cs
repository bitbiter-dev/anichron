using MetadataExtractor.IO;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>A piece of an item's data.</summary>
/// <param name="Offset">Where it starts.</param>
/// <param name="Length">Its bytes.</param>
internal readonly record struct HeifExtent(UInt128 Offset, ulong Length);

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

/// <summary>Where an item's data is.</summary>
internal sealed class HeifItemPlace
{
    private readonly HeifLocationLayout layout;
    private readonly ulong start;
    private readonly byte[] extents;

    /// <summary>Reads an item's entry in an <c>iloc</c> box.</summary>
    /// <param name="reader">The box's content, at the entry.</param>
    /// <param name="layout">How the box writes its entries.</param>
    /// <exception cref="IOException">The entry is cut short.</exception>
    public HeifItemPlace(SequentialReader reader, HeifLocationLayout layout)
    {
        this.layout = layout;
        Id = layout.ReadItemNumber(reader);
        ConstructionMethod = layout.ReadConstructionMethod(reader);
        reader.Skip(sizeof(ushort));
        start = HeifLocationLayout.ReadSized(reader, layout.BaseSize);
        Pieces = reader.GetUInt16();
        extents = reader.GetBytes(Pieces * layout.ExtentLength);
    }

    /// <summary>The item's id.</summary>
    public uint Id { get; }

    /// <summary>What the offsets count from: 0 the file, 1 the <c>idat</c> box, 2 another item.</summary>
    public int ConstructionMethod { get; }

    /// <summary>How many extents there are.</summary>
    public int Pieces { get; }

    /// <summary>Its extents in order, each read when it is asked for: a box of a few bytes can list thousands.</summary>
    /// <exception cref="IOException">Their numbers have a size no such number has.</exception>
    public IEnumerable<HeifExtent> Extents()
    {
        var reader = new SequentialByteArrayReader(extents);
        for (var piece = 0; piece < Pieces; piece++)
        {
            reader.Skip(layout.IndexSize);
            var offset = (UInt128)start + HeifLocationLayout.ReadSized(reader, layout.OffsetSize);
            yield return new(offset, HeifLocationLayout.ReadSized(reader, layout.LengthSize));
        }
    }
}
