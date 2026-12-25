namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The proxy disk's free space and the reserve the Worker leaves on it.</summary>
/// <param name="FreeBytes">The bytes free for the Worker's user.</param>
/// <param name="ReserveBytes">The bytes the Worker leaves free.</param>
internal sealed record ProxyDiskSpace(long FreeBytes, long ReserveBytes)
{
    /// <summary>Whether the disk is short of space: no more than the reserve is free.</summary>
    public bool IsShort => !Fits(0);

    /// <summary>Whether <paramref name="bytes"/> more still leave more than the reserve free.</summary>
    /// <param name="bytes">The bytes to write.</param>
    public bool Fits(long bytes) => FreeBytes - ReserveBytes > bytes;
}
