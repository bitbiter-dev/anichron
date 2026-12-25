using Anichron.Core.Domain;
using Anichron.Worker.Files;

namespace Anichron.Worker.Ingestion.Proxy;

internal interface IUprightImageSource
{
    Task<UprightImage> LoadAsync(IngestionItem item, OriginalFile original, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct);
}

internal sealed class UprightImageSource(
    IUprightImageDecoder decoder,
    IVideoFrameExtractor frameExtractor) : IUprightImageSource
{
    public async Task<UprightImage> LoadAsync(
        IngestionItem item, OriginalFile original, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct)
    {
        if (item.PrimaryMediaType == MediaType.Video)
            return await frameExtractor.ExtractAsync(VideoInput.Of(original, item.AbsolutePath), ct);
        var bytes = new byte[original.Length];
        await using (var stream = original.OpenRead())
            await stream.ReadExactlyAsync(bytes, ct);
        return await decoder.DecodeAsync(bytes, bounds, ct);
    }
}
