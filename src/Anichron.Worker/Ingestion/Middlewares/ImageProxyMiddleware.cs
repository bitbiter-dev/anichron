using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using System.IO.Abstractions;

namespace Anichron.Worker.Ingestion.Middlewares;

internal sealed partial class ImageProxyMiddleware(
    IEnumerable<IImageProxyGenerator> generators,
    BlurhashEncoder blurhashEncoder,
    IUprightImageSource imageSource,
    IProxyDirectoryStrategy proxyDirectoryStrategy,
    ProxyStagingWriter stagingWriter,
    IFileSystem fileSystem,
    ILogger<ImageProxyMiddleware> logger) : IIngestionMiddleware
{
    public int Order => IngestionOrder.ImageProxy;
    public bool CanInvoke(IngestionContext context) => true;

    public async Task InvokeAsync(IngestionContext context, IngestionDelegate next, CancellationToken ct)
    {
        await WriteProxiesAsync(context, ct);
        await next(context, ct);
    }

    private async Task WriteProxiesAsync(IngestionContext context, CancellationToken ct)
    {
        // Ordering guarantees ContentHashingMiddleware ran first; suppression is safe.
        var proxyDirectoryName = proxyDirectoryStrategy.GetDirectory(context.Config.Id, context.ContentHash!);
        ProxyBound[] bounds = [.. generators.Select(g => g.Bound), blurhashEncoder.Bound];
        using var image = await imageSource.LoadAsync(context.Item, context.Original, bounds, ct);

        var proxySteps = generators
            .Select(g => new Step(g.Bound, () => WriteProxyAsync(g)))
            .ToArray();
        Step[] allSteps = [.. proxySteps, new Step(blurhashEncoder.Bound, EncodeBlurhashAsync)];
        var orderedSteps = allSteps
            .Select(s => (Step: s, Target: s.Bound.FitTo(image.Size)))
            .OrderByDescending(s => (long)s.Target.Width * s.Target.Height)
            .ToArray();
        foreach (var (step, target) in orderedSteps)
        {
            if (image.Size != target)
                image.ShrinkTo(target);
            await step.RunAsync();
        }

        Log.ProxiesGenerated(logger, proxySteps.Length, context.Item.RelativePath);

        Task WriteProxyAsync(IImageProxyGenerator generator)
        {
            return stagingWriter.WriteAsync(
                context,
                context.AssetId,
                $"{proxyDirectoryName}/{generator.FileName}",
                generator.ProxyType,
                ProduceAsync,
                ct);

            async Task ProduceAsync(string temporaryPath, CancellationToken token)
            {
                using var copy = image.Clone();
                var bytes = await generator.GenerateAsync(copy, token);
                await fileSystem.File.WriteAllBytesAsync(temporaryPath, bytes, token);
            }
        }

        async Task EncodeBlurhashAsync()
        {
            using var copy = image.Clone();
            context.Blurhash = await blurhashEncoder.EncodeAsync(copy, ct);
        }
    }

    private sealed record Step(ProxyBound Bound, Func<Task> RunAsync);

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Debug, Message = "Generated {Count} proxy files for {RelativePath}.")]
        public static partial void ProxiesGenerated(ILogger logger, int count, string relativePath);
    }
}
