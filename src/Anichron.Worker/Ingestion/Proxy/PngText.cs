using System.IO.Compression;
using System.Text;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Cuts a PNG's text to what can turn or colour its picture.</summary>
internal static class PngText
{
    /// <summary>The most bytes of text a PNG keeps, each text counted as stored, as inflated and with its <see cref="ChunkCost"/>.</summary>
    internal const int ByteBudget = 4 * 1024 * 1024;

    /// <summary>What a text counts beyond its own bytes, so that many short ones are bounded too.</summary>
    internal const int ChunkCost = 256;

    private static bool TurnsOrColours(ReadOnlySpan<byte> keyword)
        => keyword.StartsWith("Raw profile type "u8)
           || Ascii.EqualsIgnoreCase(keyword, "XML:com.adobe.xmp"u8)
           || Ascii.EqualsIgnoreCase(keyword, "exif:Orientation"u8)
           || Ascii.EqualsIgnoreCase(keyword, "tiff:Orientation"u8);

    /// <summary>The file without the text its decoding does not need; the file itself when it has none.</summary>
    /// <param name="png">The whole file, up to its end chunk at least.</param>
    /// <remarks>Magick takes the last of two texts that say the same, so the budget goes to the last ones.</remarks>
    public static byte[] Cut(byte[] png)
    {
        var chunks = Chunks(png);
        var kept = new List<Range>(chunks.Count);
        var budgetLeft = ByteBudget;
        for (var i = chunks.Count - 1; i >= 0; i--)
        {
            if (TryKeep(png.AsSpan(chunks[i]), ref budgetLeft))
                kept.Add(chunks[i]);
        }

        return kept.Count == chunks.Count ? png : Join(png, kept);
    }

    private static List<Range> Chunks(ReadOnlySpan<byte> png)
    {
        List<Range> chunks = [];
        var rest = png[PngChunk.SignatureLength..];
        var start = PngChunk.SignatureLength;
        var ended = false;
        while (!ended && PngChunk.TryTake(ref rest, out var type, out _))
        {
            var end = png.Length - rest.Length;
            chunks.Add(start..end);
            start = end;
            ended = type.SequenceEqual("IEND"u8);
        }

        return chunks;
    }

    private static bool TryKeep(ReadOnlySpan<byte> chunk, ref int budgetLeft)
    {
        PngChunk.TryTake(ref chunk, out var type, out var body);
        var plain = type.SequenceEqual("tEXt"u8);
        var compressed = type.SequenceEqual("zTXt"u8);
        if (!plain && !compressed && !type.SequenceEqual("iTXt"u8))
            return true;

        var keyword = body[..Math.Max(body.IndexOf((byte)0), 0)];
        var afterKeyword = body[Math.Min(keyword.Length + 1, body.Length)..];
        if (!TurnsOrColours(keyword) || (!plain && afterKeyword is not [0, ..]))
            return false;

        if (body.Length + ChunkCost > budgetLeft)
            return false;
        budgetLeft -= body.Length + ChunkCost;
        if (!compressed)
            return true;

        if (!TryInflate(afterKeyword[1..], budgetLeft, out var inflated))
            return false;
        budgetLeft -= inflated;
        return true;
    }

    private static bool TryInflate(ReadOnlySpan<byte> zlib, int most, out int length)
    {
        length = 0;
        try
        {
            using var text = new ZLibStream(new MemoryStream(zlib.ToArray()), CompressionMode.Decompress);
            var inflated = new byte[most + 1];
            length = text.ReadAtLeast(inflated, inflated.Length, throwOnEndOfStream: false);
            return length <= most;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static byte[] Join(ReadOnlySpan<byte> png, List<Range> lastFirst)
    {
        var file = new byte[PngChunk.SignatureLength + lastFirst.Sum(chunk => chunk.End.Value - chunk.Start.Value)];
        png[..PngChunk.SignatureLength].CopyTo(file);
        var end = file.Length;
        foreach (var range in lastFirst)
        {
            var chunk = png[range];
            end -= chunk.Length;
            chunk.CopyTo(file.AsSpan(end));
        }

        return file;
    }
}
