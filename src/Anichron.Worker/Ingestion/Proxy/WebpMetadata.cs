namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Takes every chunk out of a WebP that is neither its picture nor its colour profile.</summary>
internal static class WebpMetadata
{
    private const byte metadataFlags = 0x0C;

    /// <summary>The file as Magick gets it, and the orientation its metadata gave.</summary>
    /// <param name="webp">The whole file, no shorter than its RIFF header says.</param>
    /// <exception cref="UnreadableImageException">The first frame of an animation ends before its own header does.</exception>
    public static BarePicture Strip(byte[] webp)
    {
        var picture = WebpAnimation.FirstFrame(webp);
        List<Range> dropped = [];
        ReadOnlySpan<byte> exif = default;
        ReadOnlySpan<byte> xmp = default;
        var chunks = WebpChunk.All(picture);
        var chunkBytes = chunks.Length;
        var start = WebpChunk.RiffHeaderLength;
        var end = start + chunkBytes;
        while (WebpChunk.TryTake(ref chunks, out var name, out var body))
        {
            var next = end - chunks.Length;
            if (exif.IsEmpty && name.SequenceEqual("EXIF"u8))
                exif = body;
            else if (xmp.IsEmpty && name.SequenceEqual("XMP "u8))
                xmp = body;

            if (!IsPicture(name))
            {
                dropped.Add(start..next);
                chunkBytes -= next - start;
            }

            start = next;
        }

        var file = BarePicture.Without(picture, dropped);
        if (dropped.Count > 0)
        {
            WebpChunk.SetSize(file, chunkBytes);
            ClearMetadataFlags(file);
        }

        return new(file, EmbeddedOrientation.OfExif(exif) ?? EmbeddedOrientation.OfXmp(xmp));
    }

    /// <summary>Makes the header announce no EXIF or XMP: libwebp gives no colour profile of a file without a chunk it announces.</summary>
    /// <param name="webp">The file.</param>
    private static void ClearMetadataFlags(byte[] webp)
    {
        if (WebpChunk.HasFlags(webp))
            webp[WebpChunk.FlagsOffset] &= unchecked((byte)~metadataFlags);
    }

    private static bool IsPicture(ReadOnlySpan<byte> name)
        => name.SequenceEqual("VP8 "u8) || name.SequenceEqual("VP8L"u8) || name.SequenceEqual("VP8X"u8) || name.SequenceEqual("ALPH"u8)
           || name.SequenceEqual("ANIM"u8) || name.SequenceEqual("ANMF"u8) || name.SequenceEqual("ICCP"u8);
}
