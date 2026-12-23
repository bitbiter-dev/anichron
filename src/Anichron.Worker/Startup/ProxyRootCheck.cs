using Anichron.Core;
using Anichron.Worker.Ingestion.Proxy;
using System.IO.Abstractions;

namespace Anichron.Worker.Startup;

/// <summary>Stops the Worker's start, before it takes any work, when it cannot write to
/// <see cref="StoragePath.ProxiesRoot"/> or to a hash folder already in it.</summary>
/// <param name="fileSystem">The proxy root's file system.</param>
/// <param name="directories">Knows the hash folders.</param>
/// <param name="processUserId">The uid the folder must belong to.</param>
internal sealed class ProxyRootCheck(IFileSystem fileSystem, IProxyDirectoryStrategy directories, ProcessUserId processUserId) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var folder = StoragePath.ProxiesRoot;
        try
        {
            await ProbeAsync(folder);
            if (fileSystem.Directory.EnumerateDirectories(StoragePath.ProxiesRoot, directories.ShardPattern).FirstOrDefault() is { } hashFolder)
            {
                folder = hashFolder;
                await ProbeAsync(folder);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"The Worker cannot write to {folder}: {ex.Message} The folder mounted at {StoragePath.ProxiesRoot} and everything "
                + $"in it must belong to the Worker's user, uid {processUserId()}: docs/self-hosting.md, \"Storage\", has the command.",
                ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task ProbeAsync(string folder)
    {
        var probe = $"{folder}/.write-check-{Guid.NewGuid():N}";
        await fileSystem.File.Create(probe).DisposeAsync();
        fileSystem.File.Delete(probe);
    }
}
