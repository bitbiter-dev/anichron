using Anichron.Core.Domain;
using System.IO.Abstractions;

namespace Anichron.Worker.Ingestion.Proxy;

internal interface IUprightImageSource
{
    Task<UprightImage> LoadAsync(IngestionItem item, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct);
}

internal sealed class UprightImageSource(
    IUprightImageDecoder decoder,
    IVideoFrameExtractor frameExtractor,
    IFileSystem fileSystem) : IUprightImageSource
{
    public async Task<UprightImage> LoadAsync(IngestionItem item, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct)
    {
        if (item.PrimaryMediaType == MediaType.Video)
            return await frameExtractor.ExtractAsync(item.AbsolutePath, ct);
        return await decoder.DecodeAsync(await fileSystem.File.ReadAllBytesAsync(item.AbsolutePath, ct), bounds, ct);
    }
}
