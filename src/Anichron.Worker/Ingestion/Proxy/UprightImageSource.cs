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
        await using var bytes = new MemoryStream();
        await using (var stream = original.OpenRead())
            await stream.CopyToAsync(bytes, ct);
        return await decoder.DecodeAsync(bytes.ToArray(), bounds, ct);
    }
}
