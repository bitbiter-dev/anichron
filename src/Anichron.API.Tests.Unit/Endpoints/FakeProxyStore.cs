using Anichron.Infrastructure.Storage;

namespace Anichron.API.Tests.Unit.Endpoints;

internal sealed class FakeProxyStore : IProxyStore
{
    public Dictionary<string, byte[]> Files { get; } = [];

    public bool RootExists() => true;

    public Stream? OpenRead(string proxyPath)
        => Files.TryGetValue(proxyPath, out var bytes) ? new MemoryStream(bytes, writable: false) : null;
}
