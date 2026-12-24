using Anichron.Core;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.Extensions.Options;
using System.IO.Abstractions;

namespace Anichron.Worker.CompactPreviews;

internal sealed partial class CompactPreviewHandler(
    EnabledStorageConfigs activeConfigs,
    IMediaAssetRepository assets,
    IUnitOfWork unitOfWork,
    IWorkQueue queue,
    IProxyDirectoryStrategy directories,
    ProxyStagingWriter writer,
    ICompactPreviewEncoder encoder,
    IFileSystem fileSystem,
    IGuidFactory guids,
    ProxyDisk disk,
    IOptions<WorkerSettings> options,
    ILogger<CompactPreviewHandler> logger) : IWorkHandler<CompactPreviewPayload, CompactPreviewResult>
{
    internal const string FileName = "compact-preview.jxl";

    public async Task<CompactPreviewResult?> RunAsync(CompactPreviewPayload payload, WorkRun run, CancellationToken ct)
    {
        if (await activeConfigs.FindAsync(CompactPreviewPayload.Kind, payload.StorageConfigId, ct) is not { } config)
            return null;

        var chunk = await assets.GetWithoutCompactPreviewAsync(config.Id, payload.After, options.Value.CompactPreviewChunkSize, ct);
        var attemptId = guids.NewGuid();
        var space = new ProxySpace(disk.Measure);
        var (converted, failed) = (0, 0);
        foreach (var asset in chunk)
        {
            var conversion = await ConvertAsync(asset, attemptId, space, ct);
            if (conversion == Conversion.WaitingForSpace)
                return await WaitForSpaceAsync(config.Id, chunk, converted, failed, ct);

            if (conversion == Conversion.Converted)
                converted++;
            else
                failed++;
            run.Progress.Report(converted + failed, chunk.Count);
        }

        var after = chunk.Count > 0 ? chunk[^1].Id : payload.After;
        var remaining = await assets.CountWithoutCompactPreviewAsync(config.Id, after, ct);
        if (remaining > 0)
            await queue.EnqueueAsync(new CompactPreviewPayload(config.Id, after), null, ct);

        Log.Finished(logger, config.Id, converted, failed, remaining);
        return new CompactPreviewResult { Converted = converted, Failed = failed, Remaining = remaining };
    }

    private async Task<CompactPreviewResult> WaitForSpaceAsync(
        Guid configId, IReadOnlyList<MediaAsset> chunk, int converted, int failed, CancellationToken ct)
    {
        var waiting = chunk.Count - converted - failed + await assets.CountWithoutCompactPreviewAsync(configId, chunk[^1].Id, ct);
        var space = disk.Measure();
        Log.WaitingForSpace(logger, space.FreeBytes, space.ReserveBytes, waiting, configId);
        return new CompactPreviewResult { Converted = converted, Failed = failed, Remaining = 0, WaitingForSpace = waiting };
    }

    private async Task<Conversion> ConvertAsync(MediaAsset asset, Guid attemptId, ProxySpace space, CancellationToken ct)
    {
        ProxyFile proxy;
        try
        {
            space.Admit(asset.Id, ProxyPart.Primary, 0);
            // Stryker disable once Linq
            var preview = asset.ProxyFiles.Single(p => p.ProxyType == ProxyType.FullPreview);
            var source = StoragePath.ResolveProxy(preview.ProxyPath)
                ?? throw new InvalidOperationException($"Proxy path {preview.ProxyPath} resolves outside the proxy root.");
            var bytes = await fileSystem.File.ReadAllBytesAsync(source, ct);
            proxy = await writer.PlaceAsync(
                asset.Id,
                $"{directories.GetDirectory(asset.StorageConfigId, asset.ContentHash)}/{FileName}",
                ProxyType.CompactPreview,
                attemptId,
                (path, token) => fileSystem.File.WriteAllBytesAsync(path, encoder.Encode(bytes), token),
                ct);
        }
        catch (Exception ex) when (ex is WaitingForSpaceException || NoSpace.Is(ex))
        {
            return Conversion.WaitingForSpace;
        }
        catch (Exception ex) when (!IngestionCancellation.IsRequested(ex, ct))
        {
            Log.Failed(logger, asset.Id, ex);
            return Conversion.Failed;
        }
        finally
        {
            space.Release(asset.Id);
        }

        assets.AddProxyFiles([proxy]);
        await unitOfWork.SaveChangesAsync(ct);
        return Conversion.Converted;
    }

    private enum Conversion
    {
        Converted = 0,
        Failed = 1,
        WaitingForSpace = 2,
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Information, Message = "Compact previews for storage config {Id}: {Converted} made, {Failed} failed, {Remaining} remaining.")]
        public static partial void Finished(ILogger logger, Guid id, int converted, int failed, int remaining);

        [LoggerMessage(
            Level = LogLevel.Warning,
            Message = "The proxy disk is short of space ({FreeBytes} bytes free, {ReserveBytes} kept in reserve): {Waiting} compact "
                + "previews of storage config {Id} wait for the next scheduled run.")]
        public static partial void WaitingForSpace(ILogger logger, long freeBytes, long reserveBytes, int waiting, Guid id);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Making the compact preview of asset {AssetId} failed.")]
        public static partial void Failed(ILogger logger, Guid assetId, Exception ex);
    }
}
