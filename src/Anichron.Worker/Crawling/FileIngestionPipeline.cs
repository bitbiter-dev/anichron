using Anichron.Core;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Files;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Anichron.Worker.Startup;
using Microsoft.Extensions.Options;
using NodaTime;
using System.Collections.Concurrent;
using System.IO.Abstractions;
using System.Threading.Channels;

namespace Anichron.Worker.Crawling;

internal interface IFileIngestionPipeline
{
    Task<CrawlRun> RunAsync(UserStorageConfig config, FailingFiles failing, IWorkProgress progress, CancellationToken ct);
}

internal sealed partial class FileIngestionPipeline(
    IServiceScopeFactory scopeFactory,
    IFileSystem fileSystem,
    IOriginalFiles originals,
    ILivePhotoLinker livePhotoLinker,
    CrawlExclusions exclusions,
    IOptions<WorkerSettings> workerOptions,
    IGuidFactory guidFactory,
    ProxyDisk proxyDisk,
    ProcessUserId processUserId,
    ILogger<FileIngestionPipeline> logger) : IFileIngestionPipeline
{
    private readonly WorkerSettings settings = workerOptions.Value;

    public async Task<CrawlRun> RunAsync(
        UserStorageConfig config, FailingFiles failing, IWorkProgress progress, CancellationToken ct)
    {
        RefuseLinkedRoot(config.RootPath);
        var tally = new CrawlTally(progress);
        var space = new ProxySpace(proxyDisk.Measure);
        var retries = new ConcurrentQueue<ListedItem>();
        await RunPassAsync(config, writer => ProduceAsync(config, failing, writer, tally, ct), tally, space, retries, ct);
        await RunPassAsync(config, writer => RequeueAsync(retries, writer, ct), tally, space, null, ct);
        return tally.Run;
    }

    private Task RunPassAsync(
        UserStorageConfig config,
        Func<ChannelWriter<ListedItem>, Task> produce,
        CrawlTally tally,
        ProxySpace space,
        ConcurrentQueue<ListedItem>? retryLater,
        CancellationToken ct)
    {
        var channel = Channel.CreateBounded<ListedItem>(
            // Stryker disable once Arithmetic,Initializer
            new BoundedChannelOptions(settings.MaxConcurrentFiles * 2)
            {
                // Stryker disable once Boolean
                SingleWriter = true,
                FullMode = BoundedChannelFullMode.Wait,
            });

        var producer = CompleteAfterAsync(produce, channel.Writer);
        var consumers = Enumerable
            .Range(0, settings.MaxConcurrentFiles)
            .Select(workerIndex => ConsumeAsync(config, channel.Reader, workerIndex, tally, space, retryLater, ct))
            .ToArray();

        return Task.WhenAll([producer, .. consumers]);
    }

    private static async Task CompleteAfterAsync(
        Func<ChannelWriter<ListedItem>, Task> produce, ChannelWriter<ListedItem> writer)
    {
        try
        {
            await produce(writer);
        }
        finally
        {
            writer.TryComplete();
        }
    }

    private static async Task RequeueAsync(
        IEnumerable<ListedItem> items, ChannelWriter<ListedItem> writer, CancellationToken ct)
    {
        foreach (var item in items)
            await writer.WriteAsync(item, ct);
    }

    private async Task ProduceAsync(
        UserStorageConfig config,
        FailingFiles failing,
        ChannelWriter<ListedItem> writer,
        CrawlTally tally,
        CancellationToken ct)
    {
        var pending = new Stack<string>([config.RootPath]);
        while (pending.TryPop(out var directory))
        {
            var (files, subdirectories) = ListDirectory(directory, config.RootPath, tally);
            await EnqueueDirectoryItemsAsync(files, config.RootPath, failing, writer, tally, ct);
            foreach (var subdirectory in subdirectories)
                pending.Push(subdirectory);
        }

        tally.Walked();
    }

    private void RefuseLinkedRoot(string rootPath)
    {
        for (var path = rootPath; path is not null; path = fileSystem.Path.GetDirectoryName(path))
        {
            if (fileSystem.FileInfo.New(path).LinkTarget is not null)
                throw new IOException($"The storage root {rootPath} is reached through the link {path}: a crawl never follows links.");
        }
    }

    private (Dictionary<string, string> Files, List<string> Subdirectories) ListDirectory(
        string directory, string rootPath, CrawlTally tally)
    {
        try
        {
            return (
                fileSystem.Directory.EnumerateFiles(directory)
                    .Where(file => !CrawlExclusions.IsExcludedFile(fileSystem.Path.GetFileName(file))
                        && !SkipsAsLink(file, rootPath, tally))
                    .Select(file => (Path: file, Fingerprint: FingerprintUnlessRefused(file, rootPath, tally)))
                    .Where(file => file.Fingerprint is not null)
                    .ToDictionary(file => file.Path, file => file.Fingerprint!, StringComparer.Ordinal),
                [.. fileSystem.Directory.EnumerateDirectories(directory)
                    .Where(subdirectory => !exclusions.IsExcludedDirectory(fileSystem.Path.GetFileName(subdirectory))
                        && !SkipsAsLink(subdirectory, rootPath, tally))]);
        }
        catch (UnauthorizedAccessException ex) when (directory == rootPath)
        {
            throw new UnauthorizedAccessException(
                $"The Worker runs as uid {processUserId()}, which may not read the storage root {rootPath}. "
                + "docs/self-hosting.md, \"Storage\", says how to give it access.",
                ex);
        }
        catch (Exception ex) when (directory != rootPath && ex is UnauthorizedAccessException or IOException)
        {
            Log.DirectoryUnreadable(logger, directory, ex);
            tally.FolderSkipped();
            return ([], []);
        }
    }

    private bool SkipsAsLink(string path, string rootPath, CrawlTally tally)
    {
        if (fileSystem.FileInfo.New(path).LinkTarget is null)
            return false;

        Log.LinkSkipped(logger, fileSystem.Path.GetRelativePath(rootPath, path));
        tally.LinkSkipped();
        return true;
    }

    private string? FingerprintUnlessRefused(string path, string rootPath, CrawlTally tally)
    {
        if (MediaFormats.Of(path) is null)
            return FileFingerprint.Unread;

        var relativePath = fileSystem.Path.GetRelativePath(rootPath, path);
        try
        {
            using var file = originals.Open(rootPath, relativePath);
            if (file is not null)
                return FileFingerprint.Of(file);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return FileFingerprint.Unread;
        }

        Log.FileRefused(logger, relativePath);
        tally.LinkSkipped();
        return null;
    }

    private async Task EnqueueDirectoryItemsAsync(
        Dictionary<string, string> filesInDirectory,
        string rootPath,
        FailingFiles failing,
        ChannelWriter<ListedItem> writer,
        CrawlTally tally,
        CancellationToken ct)
    {
        var linkResult = livePhotoLinker.Link(filesInDirectory.Keys, rootPath);

        foreach (var item in linkResult.Items)
            await EnqueueAsync(new(item, FileFingerprint.Of(item, filesInDirectory)), failing, writer, tally, ct);

        foreach (var filePath in filesInDirectory.Keys)
        {
            if (linkResult.ClaimedPaths.Contains(filePath))
                continue;

            var mediaType = MediaFormats.Of(filePath)?.Type;
            if (mediaType is null)
            {
                Log.UnsupportedFile(logger, filePath);
                tally.UnsupportedSkipped();
                continue;
            }

            var item = new SingleFileItem(filePath, fileSystem.Path.GetRelativePath(rootPath, filePath), mediaType.Value);
            await EnqueueAsync(new(item, filesInDirectory[filePath]), failing, writer, tally, ct);
        }
    }

    private async Task EnqueueAsync(
        ListedItem listed, FailingFiles failing, ChannelWriter<ListedItem> writer, CrawlTally tally, CancellationToken ct)
    {
        var item = listed.Item;
        if (failing.Skipping(item, listed.Fingerprint) is { } failure)
        {
            Log.SkippingFailing(
                logger, item.AbsolutePath, failure.Failures, failure.FirstFailedAt, failure.Reason, failure.RetryAfter);
            tally.SkippedFailing(item);
            return;
        }

        tally.Found(item);
        await writer.WriteAsync(listed, ct);
    }

    private async Task ConsumeAsync(
        UserStorageConfig config,
        ChannelReader<ListedItem> reader,
        int workerIndex,
        CrawlTally tally,
        ProxySpace space,
        ConcurrentQueue<ListedItem>? retryLater,
        CancellationToken ct)
    {
        await foreach (var listed in reader.ReadAllAsync(ct))
        {
            var item = listed.Item;
            var filename = fileSystem.Path.GetFileName(item.AbsolutePath);
            using var logScope = logger.BeginScope(
                "W{WorkerIndex} {IngestionFile}", workerIndex, filename);
            // Scoped services (e.g. DbContext) must not be shared across concurrent files.
            using var diScope = scopeFactory.CreateScope();
            var runner = diScope.ServiceProvider.GetRequiredService<IIngestionPipelineRunner>();
            var attemptId = guidFactory.NewGuid();
            try
            {
                using var original = originals.OpenOrRefuse(config.RootPath, item.RelativePath);
                using var secondary = item.SecondaryFile is { } file
                    ? new HeldSecondaryFile(file, originals.OpenOrRefuse(config.RootPath, file.RelativePath))
                    : null;
                var context = new IngestionContext
                {
                    Item = item,
                    Config = config,
                    AttemptId = attemptId,
                    Space = space,
                    Original = original,
                    Secondary = secondary,
                };
                await runner.RunAsync(context, ct);
                tally.Processed(context);
            }
            catch (Exception ex) when (IngestionCancellation.IsRequested(ex, ct))
            {
                // A shutdown or a cancel is not an item failure: stop promptly instead of draining the queue.
                throw;
            }
            catch (WaitingForSpaceException)
            {
                tally.Waited();
            }
            catch (Exception ex) when (NoSpace.Is(ex))
            {
                space.Latch();
                tally.Waited();
            }
            catch (Exception ex) when (BrokenFile.Rejected(ex))
            {
                Log.ItemBroken(logger, item.AbsolutePath, ex.Message);
                tally.Failed(FailedItem.Of(item, listed.Fingerprint, ex));
            }
            catch (Exception ex) when (retryLater is not null)
            {
                Log.ItemRetrying(logger, item.AbsolutePath, ex.Message);
                retryLater.Enqueue(listed);
            }
            catch (Exception ex)
            {
                Log.ItemFailed(logger, item.AbsolutePath, ex);
                tally.Failed(FailedItem.Of(item, listed.Fingerprint, ex));
            }
            finally
            {
                space.Release(attemptId);
            }
        }
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Debug, Message = "Skipping unsupported file type: {Path}.")]
        public static partial void UnsupportedFile(ILogger logger, string path);

        [LoggerMessage(Level = LogLevel.Error, Message = "Failed to ingest {Path}.")]
        public static partial void ItemFailed(ILogger logger, string path, Exception ex);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to ingest {Path}: {Reason}")]
        public static partial void ItemBroken(ILogger logger, string path, string reason);

        [LoggerMessage(Level = LogLevel.Debug, Message = "Failed to ingest {Path}, trying again after the walk: {Reason}")]
        public static partial void ItemRetrying(ILogger logger, string path, string reason);

        [LoggerMessage(
            Level = LogLevel.Warning,
            Message = "Skipping {Path}: it failed on {Failures} crawls in a row since {FirstFailedAt}, last with {Reason}. "
                + "It is tried again from {RetryAfter}, or as soon as it changes.")]
        public static partial void SkippingFailing(
            ILogger logger, string path, int failures, Instant firstFailedAt, string reason, Instant retryAfter);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping link {Path}: a crawl never follows links.")]
        public static partial void LinkSkipped(ILogger logger, string path);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping {Path}: it is a link, sits behind one, or is not a regular file.")]
        public static partial void FileRefused(ILogger logger, string path);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping unreadable folder {Path}.")]
        public static partial void DirectoryUnreadable(ILogger logger, string path, Exception ex);
    }
}
