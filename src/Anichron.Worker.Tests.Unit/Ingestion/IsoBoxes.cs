using System.Buffers.Binary;
using System.Text;

namespace Anichron.Worker.Tests.Unit.Ingestion;

internal static class IsoBoxes
{
    public static byte[] Box(string type, params byte[][] body)
    {
        byte[] payload = [.. body.SelectMany(part => part)];
        return [.. UInt32((uint)(8 + payload.Length)), .. Encoding.ASCII.GetBytes(type), .. payload];
    }

    public static byte[] UInt32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }
}
