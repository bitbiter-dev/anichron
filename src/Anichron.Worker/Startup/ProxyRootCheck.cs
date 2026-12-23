using Anichron.Core;
using System.IO.Abstractions;

namespace Anichron.Worker.Startup;

/// <summary>Stops the Worker's start, before it takes any work, when it cannot write to <see cref="StoragePath.ProxiesRoot"/>.</summary>
/// <param name="fileSystem">The proxy root's file system.</param>
/// <param name="processUserId">The uid the folder must belong to.</param>
public sealed class ProxyRootCheck(IFileSystem fileSystem, ProcessUserId processUserId) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var probe = $"{StoragePath.ProxiesRoot}/.write-check-{Guid.NewGuid():N}";
        try
        {
            await fileSystem.File.Create(probe).DisposeAsync();
            fileSystem.File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"The Worker cannot write to {StoragePath.ProxiesRoot}: {ex.Message} The folder mounted there must belong "
                + $"to the Worker's user, uid {processUserId()}: docs/self-hosting.md, \"Storage\", has the command.",
                ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
