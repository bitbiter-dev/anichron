using Anichron.Core.Work;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Pipeline;

namespace Anichron.Worker.Crawling;

/// <summary>What one crawl's walk and ingestion counted.</summary>
/// <param name="Result">The crawl's results summary, before the duplicate report.</param>
/// <param name="DuplicateCopies">Copies within the crawled config, counted by this crawl only.</param>
internal sealed record CrawlRun(CrawlResult Result, int DuplicateCopies)
{
    /// <summary>Rows soft-deleted while ingesting, because their path now holds other stored content.</summary>
    public int SoftDeleted { get; init; }

    public int AutoRestored { get; init; }

    /// <summary>Relative paths of every media file the walk queued, both halves of a Live Photo included.</summary>
    public IReadOnlySet<string> FoundPaths { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Whether the walk read every folder under the root.</summary>
    public bool WalkComplete { get; init; }

    /// <summary>Primary paths of the items the walk queued or skipped as failing.</summary>
    public IReadOnlySet<string> ReachedPaths { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Primary paths of the items handled without an error.</summary>
    public IReadOnlySet<string> SucceededPaths { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Items whose ingestion failed, on the retry pass too unless the file was broken.</summary>
    public IReadOnlyList<FailedItem> Failures { get; init; } = [];
}

internal sealed class CrawlTally(IWorkProgress progress)
{
    private readonly Lock gate = new();
    private readonly HashSet<string> foundPaths = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> reachedPaths = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> succeededPaths = [with(StringComparer.Ordinal)];
    private readonly List<FailedItem> failures = [];
    private long found;
    private long processed;
    private long failed;
    private long waiting;
    private long ingested;
    private int duplicateCopies;
    private int softDeleted;
    private int autoRestored;
    private int skippedLinks;
    private int skippedUnsupported;
    private int skippedFailing;
    private bool walked;
    private bool folderSkipped;

    public CrawlRun Run
    {
        get
        {
            lock (gate)
            {
                var result = new CrawlResult(found, processed, failed)
                {
                    Ingested = ingested,
                    SkippedLinks = skippedLinks,
                    SkippedUnsupported = skippedUnsupported,
                    SkippedFailing = skippedFailing,
                    WaitingForSpace = waiting,
                };
                return new CrawlRun(result, duplicateCopies)
                {
                    SoftDeleted = softDeleted,
                    AutoRestored = autoRestored,
                    FoundPaths = new HashSet<string>(foundPaths, StringComparer.Ordinal),
                    WalkComplete = walked && !folderSkipped,
                    ReachedPaths = new HashSet<string>(reachedPaths, StringComparer.Ordinal),
                    SucceededPaths = new HashSet<string>(succeededPaths, StringComparer.Ordinal),
                    Failures = [.. failures],
                };
            }
        }
    }

    public void Found(IngestionItem item) => Update(() =>
    {
        found++;
        Reached(item);
    });

    public void SkippedFailing(IngestionItem item) => Update(() =>
    {
        skippedFailing++;
        Reached(item);
    });

    private void Reached(IngestionItem item)
    {
        reachedPaths.Add(item.RelativePath);
        foundPaths.Add(item.RelativePath);
        if (item.SecondaryFile is { } secondary)
            foundPaths.Add(secondary.RelativePath);
    }

    public void FolderSkipped()
    {
        lock (gate)
            folderSkipped = true;
    }

    public void LinkSkipped()
    {
        lock (gate)
            skippedLinks++;
    }

    public void UnsupportedSkipped()
    {
        lock (gate)
            skippedUnsupported++;
    }

    public void Walked() => Update(() => walked = true);

    public void Processed(IngestionContext context) => Update(() =>
    {
        processed++;
        succeededPaths.Add(context.Item.RelativePath);
        if (context.Classification?.NeedsProcessing == true)
            ingested++;
        duplicateCopies += context.Classification?.DuplicateCopies ?? 0;
        softDeleted += context.SoftDeleted;
        autoRestored += context.AutoRestored;
    });

    public void Failed(FailedItem failure) => Update(() =>
    {
        failed++;
        failures.Add(failure);
    });

    public void Waited() => Update(() => waiting++);

    private void Update(Action change)
    {
        lock (gate)
        {
            change();
            progress.Report(processed + failed + waiting, walked ? found : null);
        }
    }
}
