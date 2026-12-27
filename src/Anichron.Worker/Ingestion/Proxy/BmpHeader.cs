using System.Buffers.Binary;

namespace Anichron.Worker.Ingestion.Proxy;

internal static class BmpHeader
{
    private const int infoHeader = 14;
    private const int compression = 30;
    private const uint shortestWithCompression = 40;
    private const uint jpeg = 4;
    private const uint png = 5;

    /// <summary>Whether the pixels are a whole JPEG or PNG, which even a header ping decodes, whatever size it has.</summary>
    /// <param name="bmp">The whole file.</param>
    public static bool HoldsAnotherPicture(ReadOnlySpan<byte> bmp)
        => bmp.Length >= compression + sizeof(uint)
           && BinaryPrimitives.ReadUInt32LittleEndian(bmp[infoHeader..]) >= shortestWithCompression
           && BinaryPrimitives.ReadUInt32LittleEndian(bmp[compression..]) is jpeg or png;
}
