using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>What a picture's Photoshop resource blocks hold that turns or colours it. Of several blocks of one kind, the last one holds.</summary>
internal readonly ref struct PhotoshopResources
{
    private const ushort profileId = 1039;
    internal const ushort IptcId = 1028;
    internal const ushort ExifId = 1058;
    internal const ushort XmpId = 1060;
    private const int smallestBlock = 12;

    public PhotoshopResources(ReadOnlySpan<byte> blocks)
    {
        while (TryTake(ref blocks, out var id, out var data))
        {
            if (id == profileId)
                ColourProfile = data;
            else if (id == ExifId)
                Exif = data;
            else if (id == XmpId)
                Xmp = data;
        }
    }

    public ReadOnlySpan<byte> ColourProfile { get; }

    public ReadOnlySpan<byte> Exif { get; }

    public ReadOnlySpan<byte> Xmp { get; }

    /// <summary>Takes the first resource off <paramref name="blocks"/>, past the blocks of another signature; false when it is cut or none is left.</summary>
    /// <param name="blocks">The blocks, left at the one after.</param>
    /// <param name="id">What the resource is.</param>
    /// <param name="data">What it holds.</param>
    internal static bool TryTake(scoped ref ReadOnlySpan<byte> blocks, out ushort id, out ReadOnlySpan<byte> data)
    {
        bool isResource;
        do
        {
            isResource = blocks.StartsWith("8BIM"u8);
            if (!TryTakeBlock(ref blocks, out id, out data))
                return false;
        }
        while (!isResource);

        return true;
    }

    private static bool TryTakeBlock(scoped ref ReadOnlySpan<byte> blocks, out ushort id, out ReadOnlySpan<byte> data)
    {
        id = 0;
        data = default;
        if (blocks.Length < smallestBlock)
            return false;

        id = BinaryPrimitives.ReadUInt16BigEndian(blocks[4..]);
        var name = 1 + blocks[6];
        var size = blocks[Math.Min(6 + name + (name % 2), blocks.Length)..];
        if (!BinaryPrimitives.TryReadUInt32BigEndian(size, out var length) || length > (uint)(size.Length - sizeof(uint)))
            return false;

        data = size.Slice(sizeof(uint), (int)length);
        var after = sizeof(uint) + data.Length;
        blocks = size[Math.Min(after + (after % 2), size.Length)..];
        return true;
    }
}
