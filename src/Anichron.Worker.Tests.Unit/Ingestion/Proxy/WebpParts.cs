using System.Text;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

internal static class WebpParts
{
    public static byte[] Riff(params byte[][] chunks)
    {
        byte[] body = [.. chunks.SelectMany(chunk => chunk)];
        return [.. "RIFF"u8, .. BitConverter.GetBytes(body.Length + 4), .. "WEBP"u8, .. body];
    }

    public static byte[] Chunk(string name, byte[] body)
        => [.. Encoding.ASCII.GetBytes(name), .. BitConverter.GetBytes(body.Length), .. body, .. new byte[body.Length % 2]];
}
