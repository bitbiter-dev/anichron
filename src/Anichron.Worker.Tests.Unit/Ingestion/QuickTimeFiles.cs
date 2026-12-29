using System.Buffers.Binary;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion;

/// <summary>Writes QuickTime files by hand.</summary>
internal static class QuickTimeFiles
{
    public const string CreationDateKey = "com.apple.quicktime.creationdate";
    public const string LocationKey = "com.apple.quicktime.location.ISO6709";

    public static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value);

    /// <summary>A header that says created 2026-10-30 06:10:41Z and, by default, a duration of 4 s.</summary>
    /// <param name="timeScale">The units a second has.</param>
    /// <param name="duration">The duration in these units.</param>
    public static byte[] MovieHeader(uint timeScale = 1000, uint duration = 4000)
        => Box("mvhd", new byte[4], UInt32(3_876_185_441), UInt32(3_876_185_441), UInt32(timeScale), UInt32(duration), new byte[80]);

    /// <summary>The same, with 64-bit times.</summary>
    /// <param name="timeScale">The units a second has.</param>
    /// <param name="durationHigh">The duration's upper half.</param>
    /// <param name="durationLow">The duration's lower half.</param>
    /// <param name="createdHigh">The creation time's upper half.</param>
    /// <param name="createdLow">The creation time's lower half.</param>
    public static byte[] LongMovieHeader(uint timeScale, uint durationHigh, uint durationLow, uint createdHigh = 0, uint createdLow = 3_876_185_441)
        => Box("mvhd", UInt32(0x01000000), UInt32(createdHigh), UInt32(createdLow), UInt32(0), UInt32(3_876_185_441),
            UInt32(timeScale), UInt32(durationHigh), UInt32(durationLow), new byte[80]);

    public static byte[] Keys(params string[] keys)
        => Box("keys", [new byte[4], UInt32((uint)keys.Length), .. keys.Select(key => Box("mdta", Utf8(key)))]);

    /// <summary>A metadata item of a key.</summary>
    /// <param name="keyIndex">The key's place in the key list, from 1.</param>
    /// <param name="data">What it holds.</param>
    public static byte[] Item(uint keyIndex, params byte[][] data)
    {
        var item = Box("    ", data);
        BinaryPrimitives.WriteUInt32BigEndian(item.AsSpan(4), keyIndex);
        return item;
    }

    public static byte[] Item(uint keyIndex, string value) => Item(keyIndex, Data(value));

    public static byte[] Data(string value, uint type = 1) => Box("data", UInt32(type), new byte[4], Utf8(value));

    public static byte[] QuickTime(params byte[][] moovAfterTheHeader) => QuickTimeWith(MovieHeader(), moovAfterTheHeader);

    public static byte[] QuickTimeWith(byte[] movieHeader, params byte[][] moovAfterTheHeader)
        => [.. Box("ftyp", Utf8("qt  "), new byte[4], Utf8("qt  ")), .. Box("moov", [movieHeader, .. moovAfterTheHeader])];
}
