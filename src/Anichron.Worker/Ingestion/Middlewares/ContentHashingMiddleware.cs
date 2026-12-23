using Anichron.Worker.Files;
using Anichron.Worker.Ingestion.Pipeline;
using System.IO.Hashing;

namespace Anichron.Worker.Ingestion.Middlewares;

internal sealed class ContentHashingMiddleware : IIngestionMiddleware
{
    public int Order => IngestionOrder.ContentHashing;
    public bool CanInvoke(IngestionContext context) => true;

    public async Task InvokeAsync(IngestionContext context, IngestionDelegate next, CancellationToken ct)
    {
        context.ContentHash = await HashFileAsync(context.Original, ct);
        if (context.Secondary is { } secondary)
            context.SecondaryHash = await HashFileAsync(secondary.Original, ct);
        await next(context, ct);
    }

    private static async Task<string> HashFileAsync(OriginalFile file, CancellationToken ct)
    {
        await using var stream = file.OpenRead();
        var hasher = new XxHash64();
        await hasher.AppendAsync(stream, ct);
        return Convert.ToHexStringLower(hasher.GetHashAndReset());
    }
}
