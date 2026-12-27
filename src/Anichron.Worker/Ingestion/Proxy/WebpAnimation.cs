using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Cuts an animated WebP to its first frame, because its decoder holds every frame it finds.</summary>
internal static class WebpAnimation
{
    private const int riffHeaderLength = 12;
    private const int chunkHeaderLength = 8;
    private const int flags = riffHeaderLength + chunkHeaderLength;
    private const byte animationFlag = 0x02;
    private const int frameHeaderLength = 16;

    /// <summary>The file with only its first frame, on the same canvas; a still picture as it is.</summary>
    /// <param name="webp">The whole file, no shorter than its RIFF header says.</param>
    /// <exception cref="UnreadableImageException">The first frame ends before its own header does.</exception>
    public static byte[] FirstFrame(byte[] webp)
    {
        if (!IsAnimated(webp))
            return webp;

        var riffLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(webp.AsSpan(4)) + chunkHeaderLength;
        ReadOnlySpan<byte> rest = webp.AsSpan(riffHeaderLength..riffLength);
        List<byte> kept = [.. webp.AsSpan(0, riffHeaderLength)];
        var hasFrame = false;
        while (TryTake(ref rest, out var name, out var body))
        {
            if (!name.SequenceEqual("ANMF"u8))
            {
                Append(kept, name, body);
            }
            else if (!hasFrame)
            {
                Append(kept, name, OnlyItsPicture(body));
                hasFrame = true;
            }
        }

        var file = kept.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(4), file.Length - chunkHeaderLength);
        return file;
    }

    private static bool IsAnimated(ReadOnlySpan<byte> webp)
        => webp.Length > flags && webp[riffHeaderLength..].StartsWith("VP8X"u8) && (webp[flags] & animationFlag) != 0;

    private static byte[] OnlyItsPicture(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < frameHeaderLength)
            throw new UnreadableImageException("The WebP's first frame ends before its own header does.");

        List<byte> kept = [.. frame[..frameHeaderLength]];
        var rest = frame[frameHeaderLength..];
        var hasBitstream = false;
        while (!hasBitstream && TryTake(ref rest, out var name, out var body))
        {
            hasBitstream = name.SequenceEqual("VP8 "u8) || name.SequenceEqual("VP8L"u8);
            if (hasBitstream || name.SequenceEqual("ALPH"u8))
                Append(kept, name, body);
        }

        return [.. kept];
    }

    private static bool TryTake(ref ReadOnlySpan<byte> rest, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> body)
    {
        name = body = [];
        if (rest.Length < chunkHeaderLength)
            return false;

        var length = BinaryPrimitives.ReadUInt32LittleEndian(rest[4..]);
        if (length > (uint)(rest.Length - chunkHeaderLength))
            return false;

        name = rest[..4];
        body = rest.Slice(chunkHeaderLength, (int)length);
        rest = rest[Math.Min(chunkHeaderLength + body.Length + Padding(body), rest.Length)..];
        return true;
    }

    private static void Append(List<byte> file, ReadOnlySpan<byte> name, ReadOnlySpan<byte> body)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, body.Length);
        file.AddRange(name);
        file.AddRange(length);
        file.AddRange(body);
        file.AddRange(new byte[Padding(body)]);
    }

    private static int Padding(ReadOnlySpan<byte> body) => body.Length % 2;
}
