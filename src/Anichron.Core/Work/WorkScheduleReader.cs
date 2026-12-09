using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;

namespace Anichron.Core.Work;

/// <summary>One schedule of a kind: a storage config's, or the kind's only one.</summary>
/// <param name="Config">The storage config and its owner, or null for a kind with one schedule.</param>
/// <param name="Time">When it runs next.</param>
public sealed record ScheduleLine(EnabledConfigWithOwner? Config, ScheduleTime Time);

/// <summary>A periodic kind as the admin sees it.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Interval">Its stored interval.</param>
/// <param name="Lines">Its schedules, by owner and then root path.</param>
public sealed record KindSchedule(WorkKind Kind, Duration Interval, IReadOnlyList<ScheduleLine> Lines);

public interface IWorkScheduleReader
{
    /// <summary>
    /// Every kind with a stored interval, per-config kinds first, each with one line per enabled storage config,
    /// or one line for a kind with a single schedule.
    /// </summary>
    /// <param name="now">The instant a schedule's due rule is applied at.</param>
    /// <param name="ct">Cancels the read.</param>
    Task<IReadOnlyList<KindSchedule>> ListAsync(Instant now, CancellationToken ct);

    /// <summary>One kind as <see cref="ListAsync"/> lists it, timed by the interval given.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="interval">Its interval.</param>
    /// <param name="now">The instant a schedule's due rule is applied at.</param>
    /// <param name="ct">Cancels the read.</param>
    Task<KindSchedule> OfAsync(WorkKind kind, Duration interval, Instant now, CancellationToken ct);
}

public sealed class WorkScheduleReader(
    IWorkScheduleIntervalReader intervals,
    IUserStorageConfigRepository configs,
    IWorkItemReader items,
    ScheduleKeys keys) : IWorkScheduleReader
{
    public async Task<IReadOnlyList<KindSchedule>> ListAsync(Instant now, CancellationToken ct)
    {
        var stored = await intervals.ReadAsync(ct);
        var kinds = stored.Keys.OrderBy(kind => !keys.IsPerConfig(kind)).ThenBy(kind => kind);
        return await SchedulesAsync([.. kinds.Select(kind => (kind, stored[kind]))], now, ct);
    }

    public async Task<KindSchedule> OfAsync(WorkKind kind, Duration interval, Instant now, CancellationToken ct)
        => (await SchedulesAsync([(kind, interval)], now, ct))[0];

    private async Task<List<KindSchedule>> SchedulesAsync(
        List<(WorkKind Kind, Duration Interval)> kinds, Instant now, CancellationToken ct)
    {
        var enabled = await configs.ListEnabledWithOwnersAsync(ct);
        var keyed = kinds.ConvertAll(kind => KeysOf(kind.Kind, enabled));
        var found = await items.ScheduleRunsAsync([.. keyed.SelectMany(lines => lines.Select(line => line.Key))], ct);
        return [.. kinds.Zip(keyed, (kind, lines) => new KindSchedule(
            kind.Kind,
            kind.Interval,
            lines.ConvertAll(line =>
                new ScheduleLine(line.Config, ScheduleTiming.Of(found[line.Key], kind.Interval, now)))))];
    }

    private List<(string Key, EnabledConfigWithOwner? Config)> KeysOf(WorkKind kind, List<EnabledConfigWithOwner> enabled)
        => keys.IsPerConfig(kind)
            ? enabled.ConvertAll(config => (keys.For(kind, config.Id), (EnabledConfigWithOwner?)config))
            : [(keys.For(kind), null)];
}
