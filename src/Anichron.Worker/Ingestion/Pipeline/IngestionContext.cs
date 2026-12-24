using Anichron.Core.Domain;
using Anichron.Worker.Files;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Proxy;

namespace Anichron.Worker.Ingestion.Pipeline;

internal sealed class IngestionContext
{
    private readonly List<ProxyFile> proxyFiles = [];
    private readonly HashSet<ProxyFile> replacedFiles = [];
    private readonly Lock proxyFilesLock = new();
    private readonly HashSet<Guid> stagedMovs = [];
    private readonly HashSet<MediaAsset> arrivals = [with(ReferenceEqualityComparer.Instance)];

    public required IngestionItem Item { get; init; }
    public required UserStorageConfig Config { get; init; }

    public required Guid AttemptId { get; init; }

    /// <summary>The work item's space on the proxy disk, which admits the item's proxies before they are made.</summary>
    public required ProxySpace Space { get; init; }

    /// <summary>The item's primary file, held for the whole item.</summary>
    public required OriginalFile Original { get; init; }

    /// <summary>The item's Live Photo video, held for the whole item.</summary>
    public HeldSecondaryFile? Secondary { get; init; }

    public Guid AssetId { get; set; }

    public string? ContentHash { get; set; }
    public string? SecondaryHash { get; set; }
    public IngestionClassification? Classification { get; set; }
    public ExtractedMedia? Extracted { get; set; }
    public string? Blurhash { get; set; }
    public MediaAsset? Asset { get; set; }

    /// <summary>Rows this item soft-deleted, counted once the save that soft-deleted them succeeded.</summary>
    public int SoftDeleted { get; private set; }

    /// <summary>Soft-deleted rows this item made active again, counted once the save that restored them succeeded.</summary>
    public int AutoRestored { get; private set; }

    /// <summary>Rows soft-deleted on tracked entities, not saved yet.</summary>
    public int StagedSoftDeleted { get; private set; }

    /// <summary>Rows made active again on tracked entities, not saved yet.</summary>
    public int StagedAutoRestored { get; private set; }

    /// <summary>The held file at a path of the item.</summary>
    /// <param name="relativePath">The primary file's path or its video's.</param>
    /// <exception cref="ArgumentException">The item holds no file at the path.</exception>
    public OriginalFile OriginalAt(string relativePath)
    {
        if (relativePath == Item.RelativePath)
            return Original;

        return Secondary is { } secondary && relativePath == secondary.File.RelativePath
            ? secondary.Original
            : throw new ArgumentException($"The item {Item.RelativePath} holds no file at {relativePath}.", nameof(relativePath));
    }

    public void StageSoftDeleted() => StagedSoftDeleted++;

    public void StageAutoRestored() => StagedAutoRestored++;

    /// <summary>Notes a row that arrived in its state; the item's next save stamps it.</summary>
    /// <param name="asset">A tracked row.</param>
    public void StageArrival(MediaAsset asset) => arrivals.Add(asset);

    /// <summary>The rows staged as arrived since the last call, which no longer holds them.</summary>
    public IReadOnlyList<MediaAsset> TakeStagedArrivals()
    {
        MediaAsset[] taken = [.. arrivals];
        arrivals.Clear();
        return taken;
    }

    /// <summary>Counts the staged changes, once a save has persisted them.</summary>
    public void CommitCounts()
    {
        (SoftDeleted, AutoRestored) = (SoftDeleted + StagedSoftDeleted, AutoRestored + StagedAutoRestored);
        (StagedSoftDeleted, StagedAutoRestored) = (0, 0);
    }

    // Image proxies register concurrently.
    public IReadOnlyList<ProxyFile> ProxyFiles()
    {
        lock (proxyFilesLock)
            return [.. proxyFiles];
    }

    public IReadOnlyList<ProxyFile> ProxyFilesOf(Guid ownerAssetId)
    {
        lock (proxyFilesLock)
            return [.. proxyFiles.Where(proxy => proxy.AssetId == ownerAssetId)];
    }

    /// <summary>The registered proxies whose final file did not exist before this attempt wrote it.</summary>
    public IReadOnlyList<ProxyFile> CreatedProxyFiles()
    {
        lock (proxyFilesLock)
            return [.. proxyFiles.Where(proxy => !replacedFiles.Contains(proxy))];
    }

    public void AddProxyFile(ProxyFile proxyFile, bool replacedExistingFile = false)
    {
        lock (proxyFilesLock)
        {
            proxyFiles.Add(proxyFile);
            if (replacedExistingFile)
                replacedFiles.Add(proxyFile);
        }
    }

    public void ReleaseProxyFiles(Guid ownerAssetId)
    {
        lock (proxyFilesLock)
            proxyFiles.RemoveAll(proxy => proxy.AssetId == ownerAssetId);
    }

    /// <summary>Notes a video whose registered proxies the item's save hands to the database.</summary>
    /// <param name="movId">The video that owns the proxies.</param>
    public void StageMovProxies(Guid movId) => stagedMovs.Add(movId);

    /// <summary>Releases the proxies of every staged video, so compensation leaves them in place.</summary>
    public void ReleaseStagedMovProxies()
    {
        foreach (var movId in stagedMovs)
            ReleaseProxyFiles(movId);
    }
}
