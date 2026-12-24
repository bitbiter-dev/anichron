using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using System.IO.Abstractions;

namespace Anichron.Worker.Tests.Unit.Ingestion;

internal static class IngestionContexts
{
    public static IngestionContext Of(
        IngestionItem item,
        IFileSystem? files = null,
        UserStorageConfig? config = null,
        Guid? attemptId = null,
        Guid assetId = default,
        string? contentHash = null,
        string? secondaryHash = null,
        IngestionClassification? classification = null,
        ExtractedMedia? extracted = null,
        string? blurhash = null,
        MediaAsset? asset = null,
        ProxySpace? space = null)
        => new()
        {
            Item = item,
            Config = config ?? new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" },
            AttemptId = attemptId ?? Guid.NewGuid(),
            Space = space ?? ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.PrimaryOf(item, files),
            Secondary = FakeOriginalFiles.SecondaryOf(item, files),
            AssetId = assetId,
            ContentHash = contentHash,
            SecondaryHash = secondaryHash,
            Classification = classification,
            Extracted = extracted,
            Blurhash = blurhash,
            Asset = asset,
        };
}
