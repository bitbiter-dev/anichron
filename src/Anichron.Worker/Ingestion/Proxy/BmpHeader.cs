using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

internal static class BmpHeader
{
    private const int infoHeaderOffset = 14;
    private const int compressionOffset = 30;
    private const uint shortestWithCompression = 40;
    private const uint jpeg = 4;
    private const uint png = 5;

    /// <summary>Whether the pixels are a whole JPEG or PNG.</summary>
    /// <param name="bmp">The whole file.</param>
    public static bool HoldsAnotherPicture(ReadOnlySpan<byte> bmp)
        => bmp.Length >= compressionOffset + sizeof(uint)
           && BinaryPrimitives.ReadUInt32LittleEndian(bmp[infoHeaderOffset..]) >= shortestWithCompression
           && BinaryPrimitives.ReadUInt32LittleEndian(bmp[compressionOffset..]) is jpeg or png;
}
