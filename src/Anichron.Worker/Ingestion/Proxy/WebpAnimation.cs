using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Cuts an animated WebP to its first frame.</summary>
internal static class WebpAnimation
{
    private const byte animationFlag = 0x02;
    private const int frameHeaderLength = 16;

    /// <summary>The file with only its first frame, on the same canvas; a still picture as it is.</summary>
    /// <param name="webp">The whole file, no shorter than its RIFF header says.</param>
    /// <exception cref="UnreadableImageException">The first frame ends before its own header does.</exception>
    public static byte[] FirstFrame(byte[] webp)
    {
        if (!IsAnimated(webp))
            return webp;

        var rest = WebpChunk.All(webp);
        List<byte> kept = [.. webp.AsSpan(0, WebpChunk.RiffHeaderLength)];
        var hasFrame = false;
        while (WebpChunk.TryTake(ref rest, out var name, out var body))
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
        WebpChunk.SetSize(file, file.Length - WebpChunk.RiffHeaderLength);
        return file;
    }

    private static bool IsAnimated(ReadOnlySpan<byte> webp)
        => WebpChunk.HasFlags(webp) && (webp[WebpChunk.FlagsOffset] & animationFlag) != 0;

    private static byte[] OnlyItsPicture(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < frameHeaderLength)
            throw new UnreadableImageException("The WebP's first frame ends before its own header does.");

        List<byte> kept = [.. frame[..frameHeaderLength]];
        var rest = frame[frameHeaderLength..];
        var hasBitstream = false;
        while (!hasBitstream && WebpChunk.TryTake(ref rest, out var name, out var body))
        {
            hasBitstream = name.SequenceEqual("VP8 "u8) || name.SequenceEqual("VP8L"u8);
            if (hasBitstream || name.SequenceEqual("ALPH"u8))
                Append(kept, name, body);
        }

        return [.. kept];
    }

    private static void Append(List<byte> file, ReadOnlySpan<byte> name, ReadOnlySpan<byte> body)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, body.Length);
        file.AddRange(name);
        file.AddRange(length);
        file.AddRange(body);
        file.AddRange(new byte[WebpChunk.Padding(body)]);
    }
}
