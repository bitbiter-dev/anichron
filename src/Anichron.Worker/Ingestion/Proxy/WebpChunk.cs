using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The chunks a WebP is made of.</summary>
internal static class WebpChunk
{
    public const int RiffHeaderLength = 12;
    public const int HeaderLength = 8;
    public const int FlagsOffset = RiffHeaderLength + HeaderLength;
    private const int riffSizeOffset = 4;

    /// <summary>The bytes the RIFF header says the file has.</summary>
    /// <param name="webp">The file.</param>
    public static ulong DeclaredLength(ReadOnlySpan<byte> webp) => (ulong)BinaryPrimitives.ReadUInt32LittleEndian(webp[riffSizeOffset..]) + HeaderLength;

    /// <summary>The chunks the RIFF header says the file has.</summary>
    /// <param name="webp">The whole file, no shorter than its RIFF header says.</param>
    public static ReadOnlySpan<byte> All(ReadOnlySpan<byte> webp)
        => webp[RiffHeaderLength..Math.Max((int)DeclaredLength(webp), RiffHeaderLength)];

    /// <summary>Takes the first chunk off <paramref name="chunks"/>; false when it is cut or none is left.</summary>
    /// <param name="chunks">The chunks, left at the one after.</param>
    /// <param name="name">The four characters of the chunk's name.</param>
    /// <param name="body">What the chunk holds, without its padding.</param>
    public static bool TryTake(scoped ref ReadOnlySpan<byte> chunks, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> body)
    {
        name = body = [];
        if (chunks.Length < HeaderLength)
            return false;

        var length = BinaryPrimitives.ReadUInt32LittleEndian(chunks[4..]);
        if (length > (uint)(chunks.Length - HeaderLength))
            return false;

        name = chunks[..4];
        body = chunks.Slice(HeaderLength, (int)length);
        chunks = chunks[Math.Min(HeaderLength + body.Length + Padding(body), chunks.Length)..];
        return true;
    }

    /// <summary>Whether the file has the extended header, whose flags say what the other chunks hold.</summary>
    /// <param name="webp">The whole file.</param>
    public static bool HasFlags(ReadOnlySpan<byte> webp) => webp.Length > FlagsOffset && webp[RiffHeaderLength..].StartsWith("VP8X"u8);

    public static int Padding(ReadOnlySpan<byte> body) => body.Length % 2;

    /// <summary>Makes the RIFF header give the size of <paramref name="chunkBytes"/>.</summary>
    /// <param name="webp">The file.</param>
    /// <param name="chunkBytes">The bytes of all its chunks.</param>
    public static void SetSize(byte[] webp, int chunkBytes)
        => BinaryPrimitives.WriteInt32LittleEndian(webp.AsSpan(riffSizeOffset), chunkBytes + RiffHeaderLength - HeaderLength);
}
