using Anichron.Core.Domain;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;

namespace Anichron.Worker.Ingestion.Classification;

internal sealed partial class ContentChangedWriter(
    StoredContent storedContent,
    PairedMovResolver pairedMovResolver,
    PairedMovProxyWriter pairedMovProxyWriter,
    CaptureZones captureZones,
    ILogger<ContentChangedWriter> logger)
    : ProcessedContentWriter(pairedMovResolver, pairedMovProxyWriter, captureZones)
{
    public override IReadOnlyCollection<FileOutcome> Outcomes => [FileOutcome.ContentChanged, FileOutcome.AutoRestoredContentChanged];

    protected override async Task<MediaAsset> WriteAssetAsync(IngestionContext context, CancellationToken ct)
    {
        var asset = context.Classification!.Primary.Stored!;
        Log.ContentChanged(logger, asset.Id, context.Item.RelativePath, asset.ContentHash, context.ContentHash!);

        var content = ContentOf(context, asset.Id);
        if (await storedContent.TakeAsync(context, asset, context.Item.RelativePath, content with { Captured = content.Captured ?? asset.Captured }, ct))
            Log.AutoRestored(logger, asset.Id, context.Item.RelativePath);

        return asset;
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Information, Message = "Asset {AssetId} at {RelativePath} changed content from {OldHash} to {NewHash}, updating it in place.")]
        public static partial void ContentChanged(ILogger logger, Guid assetId, string relativePath, string oldHash, string newHash);

        [LoggerMessage(Level = LogLevel.Debug, Message = "Auto-restored asset {AssetId} at {RelativePath} with its new content.")]
        public static partial void AutoRestored(ILogger logger, Guid assetId, string relativePath);
    }
}
