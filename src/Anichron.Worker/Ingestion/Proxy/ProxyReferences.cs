using Anichron.Core.Data;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Worker.Ingestion.Proxy;

internal interface IProxyReferences
{
    /// <summary>Whether any <see cref="ProxyFile"/> row, a soft-deleted asset's included, references the path.</summary>
    /// <param name="proxyPath">A path relative to the proxy root.</param>
    /// <param name="ct">Cancels the read.</param>
    Task<bool> IsReferencedAsync(string proxyPath, CancellationToken ct);
}

internal sealed class EfProxyReferences(AnichronDbContext db) : IProxyReferences
{
    public Task<bool> IsReferencedAsync(string proxyPath, CancellationToken ct)
        => db.ProxyFiles.IgnoreQueryFilters().AnyAsync(p => p.ProxyPath == proxyPath, ct);
}
