using Anichron.Core;
using System.IO.Abstractions;

namespace Anichron.Worker.Startup;

/// <summary>
/// Stops the Worker's start when it cannot write to <see cref="StoragePath.ProxiesRoot"/>, before it takes any work, so a
/// folder owned by another user fails once with its remedy rather than every ingestion item by item.
/// </summary>
/// <param name="fileSystem">The proxy root's file system.</param>
public sealed class ProxyRootCheck(IFileSystem fileSystem) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var probe = $"{StoragePath.ProxiesRoot}/.write-check-{Guid.NewGuid():N}";
        try
        {
            await fileSystem.File.WriteAllTextAsync(probe, string.Empty, cancellationToken);
            fileSystem.File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"The Worker cannot write to {StoragePath.ProxiesRoot}: {ex.Message} The folder mounted there must belong "
                + "to the Worker's user, uid 1654: run `chown -R 1654:1654` on it on the host "
                + "(docs/self-hosting.md, \"Upgrade\").",
                ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
