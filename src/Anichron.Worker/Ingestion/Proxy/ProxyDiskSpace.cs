namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The proxy disk's free space and the reserve the Worker leaves on it.</summary>
/// <param name="FreeBytes">The bytes free for the Worker's user.</param>
/// <param name="ReserveBytes">The bytes the Worker leaves free.</param>
internal sealed record ProxyDiskSpace(long FreeBytes, long ReserveBytes)
{
    /// <summary>Whether <paramref name="bytes"/> more still leave more than the reserve free. The disk is short of space
    /// when not even 0 fits.</summary>
    /// <param name="bytes">The bytes to write.</param>
    public bool Fits(long bytes) => FreeBytes - ReserveBytes > bytes;
}
