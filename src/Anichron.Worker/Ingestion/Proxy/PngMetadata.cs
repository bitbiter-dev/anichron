using System.IO.Compression;
using System.Text;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Takes every chunk out of a PNG that is neither its picture nor its colours.</summary>
internal static class PngMetadata
{
    /// <summary>The most bytes a text may hold, inflated; a longer one counts as missing.</summary>
    internal const int TextLimit = 4 * 1024 * 1024;

    /// <summary>What the keyword of a profile written into a text starts with; its type follows.</summary>
    internal const string RawProfile = "Raw profile type ";

    private const int bufferLength = 64 * 1024;

    private static string[] ProfileKeywords() => [RawProfile + "icc", RawProfile + "icm"];

    /// <summary>The texts that turn or colour a picture.</summary>
    private static string[] Keywords()
    {
        return
        [
            "exif:Orientation", "tiff:Orientation", "XML:com.adobe.xmp",
            RawProfile + "exif", RawProfile + "app1", RawProfile + "8bim", RawProfile + "xmp",
            .. ProfileKeywords(),
        ];
    }

    /// <summary>The file as Magick gets it, and the orientation its metadata gave.</summary>
    /// <param name="png">The whole file, up to its end chunk at least.</param>
    /// <remarks>Of two texts that say the same, the last one holds.</remarks>
    public static BarePicture Strip(byte[] png)
    {
        var keywords = Keywords();
        var texts = new Dictionary<string, Range>();
        List<Range> dropped = [];
        ReadOnlySpan<byte> exif = default;
        ReadOnlySpan<byte> rest = png.AsSpan(PngChunk.SignatureLength);
        var start = PngChunk.SignatureLength;
        var ended = false;
        while (!ended && PngChunk.TryTake(ref rest, out var type, out var body))
        {
            var chunk = start..(png.Length - rest.Length);
            start = chunk.End.Value;
            ended = type.SequenceEqual("IEND"u8);
            if (ShapesThePicture(type))
                continue;

            dropped.Add(chunk);
            if (type.SequenceEqual("eXIf"u8))
                exif = body;
            else if (IsText(type) && KeywordOf(body, keywords) is { } keyword)
                texts[keyword] = chunk;
        }

        if (start < png.Length)
            dropped.Add(start..png.Length);
        foreach (var keyword in ProfileKeywords())
        {
            if (texts.TryGetValue(keyword, out var chunk) && TextOf(png, chunk).Length > 0)
                dropped.Remove(chunk);
        }

        return Described(BarePicture.Without(png, dropped), png, texts, exif);
    }

    private static BarePicture Described(byte[] file, byte[] png, Dictionary<string, Range> texts, ReadOnlySpan<byte> exif)
    {
        var xmp = Text("XML:com.adobe.xmp");
        var metadata = new EmbeddedMetadata { Exif = exif, Xmp = xmp.Length > 0 ? xmp : Profile("xmp"), Photoshop = Profile("8bim") };
        var picture = metadata.Of(file);
        return picture with
        {
            Orientation = EmbeddedOrientation.Number(Text("exif:Orientation"))
                ?? EmbeddedOrientation.OfExif(Profile("exif"))
                ?? EmbeddedOrientation.OfExif(Profile("app1"))
                ?? picture.Orientation
                ?? EmbeddedOrientation.Number(Text("tiff:Orientation")),
        };

        byte[] Text(string keyword) => texts.TryGetValue(keyword, out var chunk) ? TextOf(png, chunk) : [];

        byte[] Profile(string type) => FromHex(Text(RawProfile + type));
    }

    /// <summary>The bytes of a profile as ImageMagick writes it into a text: a line of its type, one of its length, then hex.</summary>
    /// <param name="text">The text.</param>
    internal static byte[] FromHex(ReadOnlySpan<byte> text)
    {
        var head = text.TrimStart((byte)'\n');
        var afterType = head[(head.IndexOf((byte)'\n') + 1)..];
        var lines = afterType[(afterType.IndexOf((byte)'\n') + 1)..];
        var hex = Array.FindAll(lines.ToArray(), digit => digit != (byte)'\n');
        var bytes = new byte[hex.Length];
        Convert.FromHexString(hex, bytes, out _, out var written);
        return bytes[..written];
    }

    /// <summary>Whether the decoder needs a chunk: a critical one, or one that says how the pixels look.</summary>
    /// <param name="type">The chunk's type.</param>
    private static bool ShapesThePicture(ReadOnlySpan<byte> type)
        => char.IsAsciiLetterUpper((char)type[0])
           || type.SequenceEqual("tRNS"u8) || type.SequenceEqual("bKGD"u8) || type.SequenceEqual("pHYs"u8) || type.SequenceEqual("orNT"u8)
           || type.SequenceEqual("gAMA"u8) || type.SequenceEqual("cHRM"u8) || type.SequenceEqual("sRGB"u8)
           || type.SequenceEqual("iCCP"u8) || type.SequenceEqual("cICP"u8) || type.SequenceEqual("sBIT"u8);

    private static bool IsText(ReadOnlySpan<byte> type)
        => type.SequenceEqual("tEXt"u8) || type.SequenceEqual("zTXt"u8) || type.SequenceEqual("iTXt"u8);

    /// <summary>Which of some keywords a text has, in any case; null when it has none of them.</summary>
    /// <param name="body">What the text's chunk holds.</param>
    /// <param name="keywords">The keywords.</param>
    internal static string? KeywordOf(ReadOnlySpan<byte> body, string[] keywords)
    {
        foreach (var keyword in keywords)
        {
            if (body.Length > keyword.Length && body[keyword.Length] == 0 && Ascii.EqualsIgnoreCase(body[..keyword.Length], keyword))
                return keyword;
        }

        return null;
    }

    /// <summary>What a text says; nothing when it is over <see cref="TextLimit"/>, or broken.</summary>
    /// <param name="type">The type of the text's chunk.</param>
    /// <param name="body">What the chunk holds.</param>
    internal static byte[] TextOf(ReadOnlySpan<byte> type, ReadOnlySpan<byte> body)
    {
        var text = AfterNul(body);
        if (type.SequenceEqual("tEXt"u8))
            return text.Length > TextLimit ? [] : text.ToArray();
        if (type.SequenceEqual("zTXt"u8))
            return text is [0, ..] ? Inflate(text[1..]) : [];

        var international = AfterNul(AfterNul(text[Math.Min(2, text.Length)..]));
        return text switch
        {
            [0, ..] when international.Length <= TextLimit => international.ToArray(),
            [1, 0, ..] => Inflate(international),
            _ => [],
        };
    }

    private static byte[] TextOf(byte[] png, Range range)
    {
        ReadOnlySpan<byte> chunk = png.AsSpan(range);
        PngChunk.TryTake(ref chunk, out var type, out var body);
        return IsSkippedByMagick(type, body) ? [] : TextOf(type, body);
    }

    private static bool IsSkippedByMagick(ReadOnlySpan<byte> type, ReadOnlySpan<byte> body)
        => type.SequenceEqual("iTXt"u8) && AfterNul(body) is [not 0, ..];

    private static ReadOnlySpan<byte> AfterNul(ReadOnlySpan<byte> text) => text[(text.IndexOf((byte)0) + 1)..];

    private static byte[] Inflate(ReadOnlySpan<byte> zlib)
    {
        try
        {
            using var compressed = new ZLibStream(new MemoryStream(zlib.ToArray()), CompressionMode.Decompress);
            using var text = new MemoryStream();
            var buffer = new byte[bufferLength];
            for (var read = compressed.Read(buffer); read > 0; read = compressed.Read(buffer))
            {
                text.Write(buffer, 0, read);
                if (text.Length > TextLimit)
                    return [];
            }

            return text.ToArray();
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            return [];
        }
    }
}
