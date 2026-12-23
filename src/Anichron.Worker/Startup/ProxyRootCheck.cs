using Anichron.Core;
using System.IO.Abstractions;

namespace Anichron.Worker.Startup;

/// <summary>Stops the Worker's start, before it takes any work, when it cannot write to <see cref="StoragePath.ProxiesRoot"/>.</summary>
/// <param name="fileSystem">The proxy root's file system.</param>
/// <param name="processUser">The uid the folder must belong to.</param>
public sealed class ProxyRootCheck(IFileSystem fileSystem, ProcessUser processUser) : IHostedService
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
            var uid = processUser();
            throw new InvalidOperationException(
                $"The Worker cannot write to {StoragePath.ProxiesRoot}: {ex.Message} The folder mounted there must belong "
                + $"to the Worker's user, uid {uid}: run `chown -R {uid}:{uid}` on it on the host "
                + "(docs/self-hosting.md, \"Storage\").",
                ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
