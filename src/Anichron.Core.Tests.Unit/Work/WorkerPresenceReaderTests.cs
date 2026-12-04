using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Data;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkerPresenceReaderTests : IAsyncDisposable
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 4, 9, 0);
    private static readonly Guid Mira = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Alice = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly AnichronDbContext db = AnichronDbContexts.InMemory();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private EfWorkerPresenceReader Reader => new(db);

    public async ValueTask DisposeAsync() => await db.DisposeAsync();

    private static Instant At(int seconds) => Now + Duration.FromSeconds(seconds);

    private static WorkerPresence Presence(string name, Guid? userId, int expiresIn, int startedAgo = 3600)
        => new()
        {
            Name = name,
            UserId = userId,
            StartedAt = At(-startedAgo),
            LastSeenAt = At(expiresIn - 60),
            ExpiresAt = At(expiresIn),
        };

    private async Task SeedAsync(params WorkerPresence[] presences)
    {
        db.Users.AddRange(new User { Id = Mira, Username = "mira" }, new User { Id = Alice, Username = "alice" });
        db.WorkerPresences.AddRange(presences);
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
    }

    // ==========================================================================
    // ListAsync
    // ==========================================================================

    [Fact]
    public async Task ListAsync_ReadsEachWorkerWithItsTimesAndServedUserAsync()
    {
        await SeedAsync(Presence("mira@host", Mira, expiresIn: 30, startedAgo: 600));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().Equal(new WorkerView("mira@host", true, At(-600), At(-30), "mira"));
    }

    [Fact]
    public async Task ListAsync_AnAllUserWorkerServesNoNamedUserAsync()
    {
        await SeedAsync(Presence("*@host", null, expiresIn: 30));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().ContainSingle().Which.ServedUser.Should().BeNull();
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public async Task ListAsync_AWorkerRunsUntilItsExpiryAsync(int expiresIn, bool running)
    {
        await SeedAsync(Presence("mira@host", Mira, expiresIn));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Should().ContainSingle().Which.Running.Should().Be(running);
    }

    [Fact]
    public async Task ListAsync_OrdersRunningWorkersFirstThenByNameAsync()
    {
        await SeedAsync(
            Presence("b-stale@host", Mira, expiresIn: -10),
            Presence("d-running@host", Alice, expiresIn: 10),
            Presence("a-stale@host", Alice, expiresIn: -10),
            Presence("c-running@host", null, expiresIn: 10),
            Presence("e-expiring@host", Mira, expiresIn: 0));

        var workers = await Reader.ListAsync(Now, Ct);

        workers.Select(w => w.Name).Should().Equal(
            "c-running@host", "d-running@host", "a-stale@host", "b-stale@host", "e-expiring@host");
    }

    // ==========================================================================
    // CoverageAsync
    // ==========================================================================

    [Fact]
    public async Task CoverageAsync_NamesTheUsersRunningPerUserWorkersServeAsync()
    {
        await SeedAsync(
            Presence("mira@one", Mira, expiresIn: 10),
            Presence("mira@two", Mira, expiresIn: 10),
            Presence("alice@host", Alice, expiresIn: 0));

        var coverage = await Reader.CoverageAsync(Now, Ct);

        coverage.AllUsers.Should().BeFalse();
        coverage.Users.Should().BeEquivalentTo([Mira]);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task CoverageAsync_CountsAnAllUserWorkerOnlyWhileItRunsAsync(int expiresIn, bool allUsers)
    {
        await SeedAsync(Presence("*@host", null, expiresIn));

        var coverage = await Reader.CoverageAsync(Now, Ct);

        coverage.AllUsers.Should().Be(allUsers);
        coverage.Users.Should().BeEmpty();
    }

    [Fact]
    public async Task CoverageAsync_WithNoWorkers_ServesNobodyAsync()
    {
        await SeedAsync();

        var coverage = await Reader.CoverageAsync(Now, Ct);

        coverage.Serves(Mira).Should().BeFalse();
    }

    // ==========================================================================
    // WorkerCoverage.Serves
    // ==========================================================================

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    public void Serves_AnOwnerServedByAnAllUserOrTheirOwnWorker(bool allUsers, bool own, bool served)
        => new WorkerCoverage(allUsers, new HashSet<Guid>([own ? Mira : Alice])).Serves(Mira).Should().Be(served);
}
