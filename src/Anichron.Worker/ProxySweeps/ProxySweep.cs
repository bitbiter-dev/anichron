using Anichron.Core;
using Anichron.Core.Work;
using Anichron.Worker.Ingestion.Proxy;
using NodaTime;
using System.IO.Abstractions;

namespace Anichron.Worker.ProxySweeps;

internal sealed partial class ProxySweepHandler(
    IProxyOrphanStore store,
    IProxyReferences references,
    IProxyDirectoryStrategy directories,
    IFileSystem fileSystem,
    IClock clock,
    ILogger<ProxySweepHandler> logger) : IWorkHandler<ProxySweepPayload, ProxySweepResult>
{
    internal static Duration GracePeriod { get; } = Duration.FromHours(1);

    public async Task<ProxySweepResult?> RunAsync(ProxySweepPayload payload, WorkRun run, CancellationToken ct)
    {
        if (!fileSystem.Directory.Exists(StoragePath.ProxiesRoot))
            throw new DirectoryNotFoundException($"The proxy root {StoragePath.ProxiesRoot} is missing.");

        var writtenBefore = clock.GetCurrentInstant() - GracePeriod;
        var atRoot = await ScanRootAsync(writtenBefore, ct);
        await store.RecordAsync(run.ItemId, atRoot, ct);

        var shards = fileSystem.Directory.EnumerateDirectories(StoragePath.ProxiesRoot).Order(StringComparer.Ordinal).ToList();
        for (var i = 0; i < shards.Count; i++)
        {
            run.Progress.Report(i, shards.Count);
            await store.RecordAsync(run.ItemId, await ScanShardAsync(shards[i], writtenBefore, ct), ct);
        }

        run.Progress.Report(shards.Count, shards.Count);
        var result = await store.SummariseAsync(run.ItemId, ct);
        Log.Swept(logger, result.Orphans, result.Bytes, result.TemporaryFiles, result.ConfigsGone);
        return result;
    }

    private async Task<List<FoundOrphan>> ScanRootAsync(Instant writtenBefore, CancellationToken ct)
    {
        var found = new List<FoundOrphan>();
        foreach (var file in fileSystem.Directory.EnumerateFiles(StoragePath.ProxiesRoot))
        {
            var path = RelativePath(file);
            if (Unreferenced(file, path, writtenBefore) is { } orphan && !await references.IsReferencedAsync(path, ct))
                found.Add(orphan);
        }

        return found;
    }

    private async Task<List<FoundOrphan>> ScanShardAsync(string shard, Instant writtenBefore, CancellationToken ct)
    {
        var referenced = await store.ReferencedUnderAsync(fileSystem.Path.GetFileName(shard), ct);
        return [.. FilesUnder(shard)
            .Select(file => (File: file, Path: RelativePath(file)))
            .Where(file => !referenced.Contains(file.Path))
            .Select(file => Unreferenced(file.File, file.Path, writtenBefore))
            .OfType<FoundOrphan>()];
    }

    private IEnumerable<string> FilesUnder(string directory)
        => fileSystem.Directory.EnumerateFiles(directory)
            .Concat(fileSystem.Directory.EnumerateDirectories(directory).SelectMany(FilesUnder));

    private FoundOrphan? Unreferenced(string file, string path, Instant writtenBefore)
    {
        var stamp = ProxyFileStamp.Of(fileSystem.FileInfo.New(file));
        return stamp.LastWriteTime < writtenBefore
            ? new FoundOrphan(path, directories.StorageConfigOf(path), stamp.SizeBytes, stamp.LastWriteTime)
            : null;
    }

    private string RelativePath(string file) => fileSystem.Path.GetRelativePath(StoragePath.ProxiesRoot, file);

    private static partial class Log
    {
        [LoggerMessage(
            Level = LogLevel.Information,
            Message = "Swept the proxy root: {Orphans} orphan(s), {Bytes} B, {TemporaryFiles} temporary file(s), {ConfigsGone} storage config(s) gone.")]
        public static partial void Swept(ILogger logger, int orphans, long bytes, int temporaryFiles, int configsGone);
    }
}
