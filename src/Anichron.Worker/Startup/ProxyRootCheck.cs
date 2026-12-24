using Anichron.Core;
using Anichron.Worker.Files;
using Anichron.Worker.Ingestion.Proxy;
using System.IO.Abstractions;

namespace Anichron.Worker.Startup;

/// <summary>Stops the Worker's start, before it takes any work, when it cannot write to
/// <see cref="StoragePath.ProxiesRoot"/> or to a hash folder already in it. A disk with no space left, or over its quota,
/// only warns: deleting proxies, which frees space, needs a running Worker.</summary>
/// <param name="fileSystem">The proxy root's file system.</param>
/// <param name="directories">Knows the hash folders.</param>
/// <param name="processUserId">The uid the folder must belong to.</param>
/// <param name="logger">Warns of a full disk.</param>
internal sealed partial class ProxyRootCheck(
    IFileSystem fileSystem,
    IProxyDirectoryStrategy directories,
    ProcessUserId processUserId,
    ILogger<ProxyRootCheck> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var folder = StoragePath.ProxiesRoot;
        string? full = null;
        try
        {
            if (!await FitsAsync(folder))
            {
                full = folder;
            }

            if (fileSystem.Directory.EnumerateDirectories(StoragePath.ProxiesRoot, directories.ShardPattern).FirstOrDefault() is { } hashFolder)
            {
                folder = hashFolder;
                if (!await FitsAsync(folder))
                {
                    full ??= folder;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"The Worker cannot write to {folder}: {ex.Message} The folder mounted at {StoragePath.ProxiesRoot} and everything "
                + $"in it must belong to the Worker's user, uid {processUserId()}: docs/self-hosting.md, \"Storage\", has the command.",
                ex);
        }

        if (full is not null)
        {
            Log.OutOfSpace(logger, full);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task<bool> FitsAsync(string folder)
    {
        var probe = $"{folder}/.write-check-{Guid.NewGuid():N}";
        try
        {
            await fileSystem.File.Create(probe).DisposeAsync();
        }
        catch (IOException ex) when (LinuxFileCodes.IsOutOfSpace(ex.HResult))
        {
            return false;
        }

        fileSystem.File.Delete(probe);
        return true;
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Warning, Message = "The disk under {Folder} has no space left, or its quota is reached. "
            + "The Worker starts anyway, so that deleting proxies can free space.")]
        public static partial void OutOfSpace(ILogger logger, string folder);
    }
}
