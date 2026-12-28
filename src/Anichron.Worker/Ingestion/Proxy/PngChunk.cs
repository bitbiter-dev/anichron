using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The chunks a PNG is made of.</summary>
internal static class PngChunk
{
    public const int SignatureLength = 8;
    private const int typeOffset = 4;
    private const int bodyOffset = 8;
    private const uint framing = 12;

    /// <summary>Takes the first chunk off <paramref name="chunks"/>; false when it is cut or none is left.</summary>
    /// <param name="chunks">The chunks, left at the one after.</param>
    /// <param name="type">The four characters of the chunk's type.</param>
    /// <param name="body">What the chunk holds.</param>
    public static bool TryTake(scoped ref ReadOnlySpan<byte> chunks, out ReadOnlySpan<byte> type, out ReadOnlySpan<byte> body)
    {
        type = body = default;
        if (!BinaryPrimitives.TryReadUInt32BigEndian(chunks, out var length) || (ulong)length + framing > (ulong)chunks.Length)
            return false;

        type = chunks[typeOffset..bodyOffset];
        body = chunks.Slice(bodyOffset, (int)length);
        chunks = chunks[(int)(length + framing)..];
        return true;
    }
}
