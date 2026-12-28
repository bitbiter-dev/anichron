using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;
using System.Text;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

internal static class PngParts
{
    private const int afterHeader = 33;
    public const int Framing = 12;

    public static byte[] Chunk(string type, params byte[] body)
    {
        byte[] typed = [.. Encoding.ASCII.GetBytes(type), .. body];
        var framed = new byte[typed.Length + Framing - 4];
        BinaryPrimitives.WriteInt32BigEndian(framed, body.Length);
        typed.CopyTo(framed, 4);
        BinaryPrimitives.WriteUInt32BigEndian(framed.AsSpan(framed.Length - 4), Crc32.HashToUInt32(typed));
        return framed;
    }

    public static byte[] Text(string keyword, string text) => Chunk("tEXt", [.. Encoding.Latin1.GetBytes($"{keyword}\0{text}")]);

    public static byte[] CompressedText(string keyword, string text)
        => Chunk("zTXt", [.. Encoding.Latin1.GetBytes($"{keyword}\0\0"), .. Deflated(text)]);

    public static byte[] InternationalText(string keyword, string text)
        => Chunk("iTXt", [.. Encoding.Latin1.GetBytes($"{keyword}\0\0\0\0\0{text}")]);

    public static byte[] CompressedInternationalText(string keyword, string text)
        => Chunk("iTXt", [.. Encoding.Latin1.GetBytes($"{keyword}\0\u0001\0\0\0"), .. Deflated(text)]);

    private static byte[] Deflated(string text)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal))
            zlib.Write(Encoding.Latin1.GetBytes(text));
        return compressed.ToArray();
    }

    public static string Xmp(int orientation)
        => "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>"
           + "<rdf:Description rdf:about='' xmlns:tiff='http://ns.adobe.com/tiff/1.0/'>"
           + $"<tiff:Orientation>{orientation}</tiff:Orientation></rdf:Description></rdf:RDF></x:xmpmeta>";

    /// <summary>A Photoshop resource block.</summary>
    /// <param name="id">What the block holds: 1058 for EXIF, 1039 for an ICC profile.</param>
    /// <param name="data">An even number of bytes.</param>
    public static byte[] Photoshop(ushort id, byte[] data)
        => [.. "8BIM"u8, (byte)(id >> 8), (byte)id, 0, 0, (byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length, .. data];

    /// <summary>A profile as ImageMagick writes it into a text chunk.</summary>
    /// <param name="type">What the profile is.</param>
    /// <param name="profile">Its bytes.</param>
    public static string RawProfile(string type, byte[] profile)
        => $"\n{type}\n{profile.Length,8}\n{string.Join('\n', Convert.ToHexStringLower(profile).Chunk(72).Select(line => new string(line)))}\n";

    public static byte[] ExifOrientation(byte orientation)
        => [.. "Exif\0\0II"u8, 0x2A, 0, 8, 0, 0, 0, 1, 0, 0x12, 1, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0, 0, 0, 0, 0];

    public static byte[] WithBeforePixels(byte[] png, params byte[][] chunks)
        => [.. png[..afterHeader], .. chunks.SelectMany(chunk => chunk), .. png[afterHeader..]];

    public static byte[] WithAfterPixels(byte[] png, params byte[][] chunks)
        => [.. png[..^Framing], .. chunks.SelectMany(chunk => chunk), .. png[^Framing..]];
}
