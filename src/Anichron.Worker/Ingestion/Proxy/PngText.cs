using System.IO.Compression;
using System.Text;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Cuts a PNG's text to what turns or colours its picture.</summary>
internal static class PngText
{
    /// <summary>The most bytes of text a PNG keeps, each counted as stored and as inflated.</summary>
    internal const int ByteBudget = 1024 * 1024;

    private static bool IsRead(ReadOnlySpan<byte> keyword)
        => Ascii.EqualsIgnoreCase(keyword, "Raw profile type exif"u8)
           || Ascii.EqualsIgnoreCase(keyword, "Raw profile type APP1"u8)
           || Ascii.EqualsIgnoreCase(keyword, "Raw profile type icc"u8)
           || Ascii.EqualsIgnoreCase(keyword, "Raw profile type icm"u8)
           || Ascii.EqualsIgnoreCase(keyword, "exif:Orientation"u8)
           || Ascii.EqualsIgnoreCase(keyword, "tiff:Orientation"u8);

    /// <summary>The file without the text its decoding does not need; the file itself when it has none.</summary>
    /// <param name="png">The whole file, up to its end chunk at least.</param>
    /// <remarks>Magick takes the last of two texts that say the same, so the budget goes to the last ones.</remarks>
    public static byte[] Cut(byte[] png)
    {
        var chunks = Chunks(png);
        var kept = new List<Range>(chunks.Count);
        var left = ByteBudget;
        for (var i = chunks.Count - 1; i >= 0; i--)
        {
            if (IsKept(png.AsSpan(chunks[i]), ref left))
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

    private static bool IsKept(ReadOnlySpan<byte> chunk, ref int left)
    {
        PngChunk.TryTake(ref chunk, out var type, out var body);
        if (type.SequenceEqual("iTXt"u8))
            return false;

        var compressed = type.SequenceEqual("zTXt"u8);
        if (!compressed && !type.SequenceEqual("tEXt"u8))
            return true;

        var keyword = body[..Math.Max(body.IndexOf((byte)0), 0)];
        if (!IsRead(keyword))
            return false;

        var most = left + 1;
        var stored = Math.Min(body.Length, most);
        left -= stored;
        if (compressed)
            left -= InflatedLength(body[Math.Min(keyword.Length + 2, stored)..stored], most - stored);
        return left >= 0;
    }

    private static int InflatedLength(ReadOnlySpan<byte> zlib, int most)
    {
        try
        {
            using var text = new ZLibStream(new MemoryStream(zlib.ToArray()), CompressionMode.Decompress);
            return text.ReadAtLeast(new byte[most], most, throwOnEndOfStream: false);
        }
        catch (InvalidDataException)
        {
            return most;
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
