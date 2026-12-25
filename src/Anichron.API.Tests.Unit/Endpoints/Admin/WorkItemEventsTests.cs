using Anichron.API.Endpoints.Admin;
using Anichron.API.Security;
using Anichron.API.Settings;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Time;
using Microsoft.Extensions.Options;
using NodaTime.Text;

namespace Anichron.API.Tests.Unit.Endpoints.Admin;

public sealed class WorkItemEventsTests : IAsyncDisposable
{
    private static readonly Instant Start = Instant.FromUtc(2026, 10, 18, 9, 0);
    private static readonly Guid A = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid B = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private readonly Timeline timeline = new();
    private static readonly Guid UserId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid Stamp = Guid.Parse("57a30000-0000-0000-0000-000000000001");

    private readonly IWorkItemReader reader = Substitute.For<IWorkItemReader>();
    private readonly IAccessTokenCheck check = Substitute.For<IAccessTokenCheck>();
    private bool current = true;
    private AccessToken? streamed;
    private readonly Queue<IReadOnlyList<WorkItemView>> polls = new();
    private Instant? latest = At(100);

    public WorkItemEventsTests()
    {
        reader.LatestUpdateAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            timeline.Record("latest");
            return latest;
        });
        reader.UpdatedSinceAsync(Arg.Any<Instant>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            timeline.Record($"since {Iso(call.Arg<Instant>())}");
            return polls.TryDequeue(out var poll) ? poll : [];
        });
        check.IsCurrentAsync(Arg.Is<AccessToken>(token => token == streamed), Arg.Any<CancellationToken>()).Returns(_ => current);
    }

    public ValueTask DisposeAsync() => timeline.DisposeAsync();

    private static Instant At(int seconds) => Start + Duration.FromSeconds(seconds);

    private static string Iso(Instant instant) => InstantPattern.ExtendedIso.Format(instant);

    private static WorkItemView Changed(Guid id, int updatedAt)
        => new(id, WorkKind.Crawl, null, null, null, null, Start, WorkItemStatus.Running, 1, 0, "all@host",
            Start, null, At(updatedAt), new WorkProgress(3, null), null, null, null);

    private void Stream(string? lastEventId = null, double intervalSeconds = 2, double expiresInSeconds = 3600)
    {
        var events = new WorkItemEvents(
            reader, check, timeline.Clock, Options.Create(new WorkItemEventsSettings { IntervalSeconds = intervalSeconds }));
        var expiresAt = Instant.FromDateTimeOffset(timeline.Clock.GetUtcNow()) + Duration.FromSeconds(expiresInSeconds);
        var token = new AccessToken(UserId, Stamp, expiresAt, IsAdmin: true, MustChangePassword: false);
        streamed = token with { };
        timeline.Watch(Task.Run(async () =>
        {
            await foreach (var item in events.StreamAsync(token, lastEventId, timeline.Lifetime))
                timeline.Record($"{item.EventType} {item.Data.Id:N} {item.Data.UpdatedAt} id {item.EventId}");
        }, CancellationToken.None));
    }

    private static string Event(Guid id, int updatedAt, int cursor)
        => $"work-item {id:N} {Iso(At(updatedAt))} id {Iso(At(cursor))}";

    [Fact]
    public Task StreamAsync_NoLastEventId_StartsFromTheLatestChangeLessTheLookbackAsync()
    {
        Stream();

        return timeline.ExpectAsync(new Called("latest"), new Called($"since {Iso(At(90))}"), new TimerArmed(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public Task StreamAsync_NoItemsYet_StartsFromTheBeginningAsync()
    {
        latest = null;

        Stream();

        return timeline.ExpectAsync(new Called("latest"), new Called("since 1969-12-31T23:59:50Z"));
    }

    [Fact]
    public Task StreamAsync_LastEventId_ResumesFromItWithoutAskingForTheLatestAsync()
    {
        Stream(lastEventId: Iso(At(40)));

        return timeline.ExpectAsync(new Called($"since {Iso(At(30))}"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-time")]
    [InlineData("2026-10-18")]
    public Task StreamAsync_UnreadableLastEventId_StartsFromTheLatestChangeAsync(string lastEventId)
    {
        Stream(lastEventId);

        return timeline.ExpectAsync(new Called("latest"), new Called($"since {Iso(At(90))}"));
    }

    [Fact]
    public Task StreamAsync_EmitsEachChangedItemWithTheCursorAsItsIdAsync()
    {
        polls.Enqueue([Changed(A, 101), Changed(B, 104)]);

        Stream();

        return timeline.ExpectAsync(
            new Called("latest"),
            new Called($"since {Iso(At(90))}"),
            new Called(Event(A, 101, cursor: 101)),
            new Called(Event(B, 104, cursor: 104)),
            new TimerArmed(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task StreamAsync_AfterTheInterval_ReQueriesFromTheAdvancedCursorAsync()
    {
        polls.Enqueue([Changed(A, 105)]);
        Stream(intervalSeconds: 7.5);
        await timeline.ExpectAsync(
            new Called("latest"), new Called($"since {Iso(At(90))}"), new Called(Event(A, 105, cursor: 105)),
            new TimerArmed(TimeSpan.FromSeconds(7.5)));

        timeline.Clock.Advance(TimeSpan.FromSeconds(7.5));

        await timeline.ExpectAsync(
            new TimerFired(TimeSpan.FromSeconds(7.5)), new Called($"since {Iso(At(95))}"), new TimerArmed(TimeSpan.FromSeconds(7.5)));
    }

    [Fact]
    public async Task StreamAsync_ItemAlreadySentUnchanged_IsNotSentAgainAsync()
    {
        polls.Enqueue([Changed(A, 105)]);
        polls.Enqueue([Changed(A, 105), Changed(B, 106)]);
        Stream();
        await timeline.ExpectAsync(
            new Called("latest"), new Called($"since {Iso(At(90))}"), new Called(Event(A, 105, cursor: 105)),
            new TimerArmed(TimeSpan.FromSeconds(2)));

        timeline.Clock.Advance(TimeSpan.FromSeconds(2));

        await timeline.ExpectAsync(
            new TimerFired(TimeSpan.FromSeconds(2)), new Called($"since {Iso(At(95))}"),
            new Called(Event(B, 106, cursor: 106)), new TimerArmed(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task StreamAsync_ItemChangedAgain_IsSentAgainAsync()
    {
        polls.Enqueue([Changed(A, 105)]);
        polls.Enqueue([Changed(A, 107)]);
        Stream();
        await timeline.ExpectAsync(
            new Called("latest"), new Called($"since {Iso(At(90))}"), new Called(Event(A, 105, cursor: 105)),
            new TimerArmed(TimeSpan.FromSeconds(2)));

        timeline.Clock.Advance(TimeSpan.FromSeconds(2));

        await timeline.ExpectAsync(
            new TimerFired(TimeSpan.FromSeconds(2)), new Called($"since {Iso(At(95))}"),
            new Called(Event(A, 107, cursor: 107)));
    }

    [Fact]
    public async Task StreamAsync_ChangeCommittedBehindTheCursor_IsStillSentAndKeepsTheCursorAsync()
    {
        polls.Enqueue([Changed(A, 105)]);
        polls.Enqueue([Changed(B, 103)]);
        Stream();
        await timeline.ExpectAsync(
            new Called("latest"), new Called($"since {Iso(At(90))}"), new Called(Event(A, 105, cursor: 105)),
            new TimerArmed(TimeSpan.FromSeconds(2)));

        timeline.Clock.Advance(TimeSpan.FromSeconds(2));

        await timeline.ExpectAsync(
            new TimerFired(TimeSpan.FromSeconds(2)), new Called($"since {Iso(At(95))}"),
            new Called(Event(B, 103, cursor: 105)));
    }

    [Fact]
    public Task StreamAsync_ItemsBehindTheStartingCursor_KeepTheCursorAsync()
    {
        polls.Enqueue([Changed(A, 95)]);

        Stream();

        return timeline.ExpectAsync(
            new Called("latest"), new Called($"since {Iso(At(90))}"), new Called(Event(A, 95, cursor: 100)));
    }

    [Fact]
    public async Task StreamAsync_TokenExpiresBeforeTheInterval_WaitsOnlyUntilItExpiresThenEndsAsync()
    {
        Stream(expiresInSeconds: 1.5);
        await timeline.ExpectAsync(
            new Called("latest"), new Called($"since {Iso(At(90))}"), new TimerArmed(TimeSpan.FromSeconds(1.5)));

        timeline.Clock.Advance(TimeSpan.FromSeconds(1.5));

        await timeline.ExpectAsync(new TimerFired(TimeSpan.FromSeconds(1.5)), new Finished(TaskStatus.RanToCompletion));
    }

    [Fact]
    public Task StreamAsync_TokenExpiringNow_EndsWithoutQueryingAsync()
    {
        Stream(expiresInSeconds: 0);

        return timeline.ExpectAsync(new Called("latest"), new Finished(TaskStatus.RanToCompletion));
    }

    [Fact]
    public Task StreamAsync_TokenNoLongerCurrent_EndsWithoutQueryingAsync()
    {
        current = false;

        Stream();

        return timeline.ExpectAsync(new Called("latest"), new Finished(TaskStatus.RanToCompletion));
    }

    [Fact]
    public async Task StreamAsync_StampRenewedWhileOpen_EndsAtTheNextTurnAsync()
    {
        Stream();
        await timeline.ExpectAsync(
            new Called("latest"), new Called($"since {Iso(At(90))}"), new TimerArmed(TimeSpan.FromSeconds(2)));

        current = false;
        timeline.Clock.Advance(TimeSpan.FromSeconds(2));

        await timeline.ExpectAsync(new TimerFired(TimeSpan.FromSeconds(2)), new Finished(TaskStatus.RanToCompletion));
    }

    [Fact]
    public Task StreamAsync_TokenExpiresDuringAQuery_EndsWithoutWaitingAsync()
    {
        reader.UpdatedSinceAsync(Arg.Any<Instant>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            timeline.Clock.Advance(TimeSpan.FromSeconds(3));
            return [];
        });

        Stream(expiresInSeconds: 1);

        return timeline.ExpectAsync(new Called("latest"), new Finished(TaskStatus.RanToCompletion));
    }
}
