using Anichron.Core;
using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;
using System.IO.Abstractions;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Measures the disk that holds <see cref="StoragePath.ProxiesRoot"/>.</summary>
/// <param name="fileSystem">The proxy root's file system.</param>
/// <param name="options">The reserve.</param>
internal sealed class ProxyDisk(IFileSystem fileSystem, IOptions<WorkerSettings> options)
{
    private const double bytesPerGigabyte = 1_000_000_000;

    public ProxyDiskSpace Measure() => new(
        fileSystem.DriveInfo.New(StoragePath.ProxiesRoot).AvailableFreeSpace,
        (long)(options.Value.ProxyReserveGigabytes * bytesPerGigabyte));
}
