namespace Anichron.Worker.Tests.Unit.Ingestion;

internal static class JpegParts
{
    /// <summary>A JPEG of some parts, with no end marker of its own.</summary>
    /// <param name="parts">What follows its start marker.</param>
    public static byte[] Jpeg(params byte[][] parts) => [0xFF, 0xD8, .. parts.SelectMany(part => part)];

    /// <summary>A JPEG of some parts, with its end marker.</summary>
    /// <param name="parts">What is between its markers.</param>
    public static byte[] WholeJpeg(params byte[][] parts) => [.. Jpeg(parts), 0xFF, 0xD9];

    public static byte[] Segment(byte marker, params byte[] body) => [0xFF, marker, .. IsoBoxes.UInt16(body.Length + 2), .. body];

    public static byte[] ExifSegment(byte[] block) => Segment(0xE1, [.. "Exif\0\0"u8, .. block]);
}
