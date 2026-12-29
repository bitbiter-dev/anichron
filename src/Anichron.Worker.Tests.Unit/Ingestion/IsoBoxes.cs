using System.Buffers.Binary;
using System.Text;

namespace Anichron.Worker.Tests.Unit.Ingestion;

internal static class IsoBoxes
{
    public const string SmallerThanItsHeader = "A HEIF box is smaller than its header.";

    public static byte[] SevenByteBox => [0, 0, 0, 7, (byte)'f', (byte)'r', (byte)'e'];

    public static byte[] Hex(string hex) => Convert.FromHexString(hex.Replace(" ", "", StringComparison.Ordinal));

    /// <summary>A box.</summary>
    /// <param name="type">Its type, one character per byte.</param>
    /// <param name="body">What it holds.</param>
    public static byte[] Box(string type, params byte[][] body)
    {
        byte[] payload = [.. body.SelectMany(part => part)];
        return [.. UInt32((uint)(8 + payload.Length)), .. Encoding.Latin1.GetBytes(type), .. payload];
    }

    public static byte[] FullBox(string type, byte version, uint flags, params byte[][] body)
        => Box(type, [UInt32(((uint)version << 24) | flags), .. body]);

    public static byte[] UInt16(int value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)value);
        return bytes;
    }

    public static byte[] UInt32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }
}
