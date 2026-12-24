using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;

namespace Anichron.Worker.Ingestion.Middlewares;

/// <summary>Lets an item that needs new proxies on only when they fit on the proxy disk, before anything is decoded.</summary>
/// <param name="admission">Admits the item's files.</param>
internal sealed class ProxySpaceMiddleware(ProxyAdmission admission) : IIngestionMiddleware
{
    public int Order => IngestionOrder.ProxySpace;
    public bool CanInvoke(IngestionContext context) => context.Classification!.NeedsProcessing;

    public Task InvokeAsync(IngestionContext context, IngestionDelegate next, CancellationToken ct)
    {
        admission.AdmitPrimary(context);
        if (context.Secondary is not null && context.Classification!.Secondary is { DefersToAnotherRow: false })
            admission.AdmitVideo(context);
        return next(context, ct);
    }
}
