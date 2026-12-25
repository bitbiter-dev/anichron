using Anichron.API.Security;
using Anichron.API.Settings;
using Anichron.Core.Work;
using Microsoft.Extensions.Options;
using NodaTime.Text;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;

namespace Anichron.API.Endpoints.Admin;

public sealed class WorkItemEvents(
    IWorkItemReader reader, IAccessTokenCheck check, TimeProvider time, IOptions<WorkItemEventsSettings> settings)
{
    internal const string EventType = "work-item";

    internal static Duration Lookback => Duration.FromSeconds(10);

    /// <summary>
    /// Every work item that changes from the cursor on, re-queried at the configured interval. Each
    /// event's id is the cursor after it, so a reconnect that sends it as Last-Event-ID resumes there.
    /// </summary>
    /// <param name="token">The access token the stream was opened with; the stream ends once it expires or is refused.</param>
    /// <param name="lastEventId">The cursor to resume from; without a readable one, the latest change.</param>
    /// <param name="ct">Ends the stream.</param>
    /// <returns>One event per changed item; an item may arrive twice, never not at all.</returns>
    public async IAsyncEnumerable<SseItem<WorkItemDto>> StreamAsync(
        AccessToken token, string? lastEventId, [EnumeratorCancellation] CancellationToken ct)
    {
        var cursor = ParseEventId(lastEventId) ?? await reader.LatestUpdateAsync(ct) ?? NodaConstants.UnixEpoch;
        var interval = TimeSpan.FromSeconds(settings.Value.IntervalSeconds);
        var expiresAt = token.ExpiresAt.ToDateTimeOffset();
        var sent = new HashSet<(Guid, Instant)>();
        while (!ct.IsCancellationRequested && time.GetUtcNow() < expiresAt && await check.IsCurrentAsync(token.UserId, token.Stamp, ct))
        {
            var changed = await reader.UpdatedSinceAsync(cursor - Lookback, ct);
            foreach (var item in changed.Where(item => !sent.Contains((item.Id, item.UpdatedAt))))
            {
                cursor = Instant.Max(cursor, item.UpdatedAt);
                yield return new SseItem<WorkItemDto>(WorkItemDtoMapper.ToDto(item), EventType)
                {
                    EventId = FormatEventId(cursor),
                };
            }

            sent = [.. changed.Select(item => (item.Id, item.UpdatedAt))];
            var left = expiresAt - time.GetUtcNow();
            await Task.Delay(TimeSpan.FromTicks(Math.Max(0, Math.Min(interval.Ticks, left.Ticks))), time, ct);
        }
    }

    /// <summary>The event id that resumes the stream at <paramref name="cursor"/>.</summary>
    /// <param name="cursor">The point to resume from.</param>
    internal static string FormatEventId(Instant cursor) => InstantPattern.ExtendedIso.Format(cursor);

    private static Instant? ParseEventId(string? lastEventId)
        => lastEventId is not null && InstantPattern.ExtendedIso.Parse(lastEventId) is { Success: true } parsed
            ? parsed.Value
            : null;
}
