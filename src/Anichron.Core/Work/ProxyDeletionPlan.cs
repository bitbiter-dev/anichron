using Anichron.Core.Data.Repository;

namespace Anichron.Core.Work;

/// <summary>
/// The deletions a request queues, in queue order: one per enabled storage config, by id, then one unscoped
/// deletion for orphans of a config that is disabled, no longer exists, or of none.
/// </summary>
public static class ProxyDeletionPlan
{
    /// <summary>Deletions of every unprocessed orphan of the sweep, with no selection.</summary>
    /// <param name="sweepId">The sweep.</param>
    /// <param name="pendingConfigs">Each enabled config, null for none, that the sweep's unprocessed orphans name.</param>
    public static IReadOnlyList<ProxyDeletionPayload> ForAll(Guid sweepId, IEnumerable<Guid?> pendingConfigs)
        => [.. InQueueOrder(pendingConfigs.Distinct(), config => config)
            .Select(config => new ProxyDeletionPayload(sweepId, config, null))];

    /// <summary>Deletions of the selected orphans, each holding the ids of its scope's orphans.</summary>
    /// <param name="sweepId">The sweep.</param>
    /// <param name="selected">The selected orphans and their enabled configs.</param>
    public static IReadOnlyList<ProxyDeletionPayload> ForSelection(Guid sweepId, IEnumerable<ProxyOrphanScope> selected)
        => [.. InQueueOrder(selected.GroupBy(o => o.EnabledStorageConfigId), group => group.Key)
            .Select(group => new ProxyDeletionPayload(sweepId, group.Key, [.. group.Select(o => o.Id)]))];

    /// <summary>
    /// Queues the plan's deletions in order. A scoped deletion the queue refuses, its config disabled or removed
    /// since the plan was made, joins the unscoped one, which then covers its orphans.
    /// </summary>
    /// <param name="queue">The work queue.</param>
    /// <param name="plan">The deletions, from <see cref="ForAll"/> or <see cref="ForSelection"/>.</param>
    /// <param name="requestedBy">The requesting user.</param>
    /// <param name="ct">Cancels the enqueues.</param>
    /// <returns>The queued items' ids.</returns>
    public static async Task<IReadOnlyList<Guid>> QueueAsync(
        IWorkQueue queue, IReadOnlyList<ProxyDeletionPayload> plan, Guid requestedBy, CancellationToken ct)
    {
        var queued = new List<Guid>();
        var unscoped = plan.SingleOrDefault(d => d.StorageConfigId is null);
        foreach (var scoped in plan.Where(d => d.StorageConfigId is not null))
        {
            if (await queue.EnqueueAsync(scoped, requestedBy, ct) is { } enqueued)
                queued.Add(enqueued.Id);
            else
                unscoped = Joined(unscoped, scoped);
        }

        if (unscoped is not null && await queue.EnqueueAsync(unscoped, requestedBy, ct) is { } fallback)
            queued.Add(fallback.Id);
        return queued;
    }

    private static ProxyDeletionPayload Joined(ProxyDeletionPayload? unscoped, ProxyDeletionPayload refused)
        => unscoped switch
        {
            null => refused with { StorageConfigId = null },
            { OrphanIds: null } => unscoped,
            { OrphanIds: { } selected } => unscoped with { OrphanIds = [.. selected, .. refused.OrphanIds!] },
        };

    private static IOrderedEnumerable<T> InQueueOrder<T>(IEnumerable<T> scopes, Func<T, Guid?> configOf)
        => scopes.OrderBy(s => configOf(s) is null).ThenBy(configOf);
}
