using Anichron.Core.Data.Repository;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Tests.Integration.Identity;

public sealed class SignInFailuresTests(PostgresServer server)
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 10, 12, 0);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<SignInFailureCount> RecordAsync(string connectionString, string name, Instant at)
    {
        await using var db = PostgresServer.Context(connectionString);
        return await new EfSignInFailures(db).RecordAsync(name, at, Ct);
    }

    private static async Task<SignInFailureCount> RecordTimesAsync(string connectionString, string name, Instant at, int times)
    {
        SignInFailureCount? last = null;
        for (var i = 0; i < times; i++)
            last = await RecordAsync(connectionString, name, at);
        return last!;
    }

    [Fact]
    public async Task RecordAsync_ConcurrentFirstTries_CountEveryOneAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);

        var counts = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => RecordAsync(connectionString, "mira", Now), Ct)));

        counts.Select(c => c.Failures).Should().BeEquivalentTo([1, 2, 3, 4, 5, 6, 7, 8]);
    }

    [Fact]
    public async Task RecordAsync_EachTryBeforeTheLast_KeepsTheCountFiveIdleMinutesAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await RecordTimesAsync(connectionString, "mira", Now, times: 8);

        var ninth = await RecordAsync(connectionString, "mira", Now + Duration.FromMinutes(1));

        ninth.Should().Be(new SignInFailureCount(9, Instant.FromUtc(2026, 12, 10, 12, 6)));
    }

    [Fact]
    public async Task RecordAsync_TheLastAllowedTry_StartsAFiveMinuteCooldownAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await RecordTimesAsync(connectionString, "mira", Now, times: 9);

        var tenth = await RecordAsync(connectionString, "mira", Now + Duration.FromMinutes(1));
        var eleventh = await RecordAsync(connectionString, "mira", Now + Duration.FromMinutes(2));

        Assert.Multiple(() =>
        {
            tenth.Should().Be(new SignInFailureCount(10, Instant.FromUtc(2026, 12, 10, 12, 6)));
            eleventh.Should().Be(new SignInFailureCount(11, Instant.FromUtc(2026, 12, 10, 12, 6)));
        });
    }

    [Fact]
    public async Task RecordAsync_InACooldown_CountsOnWithoutExtendingItAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await RecordTimesAsync(connectionString, "mira", Now, times: 10);

        var racing = await RecordAsync(connectionString, "mira", Now + Duration.FromMinutes(1));

        racing.Should().Be(new SignInFailureCount(11, Instant.FromUtc(2026, 12, 10, 12, 5)));
    }

    [Fact]
    public async Task RecordAsync_TheNameAsTyped_CountsAsItsNormalisedNameAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await RecordAsync(connectionString, " Mira ", Now);

        var second = await RecordAsync(connectionString, "mira", Now);

        second.Failures.Should().Be(2);
    }

    [Fact]
    public async Task RecordAsync_FiveIdleMinutesAfterTheLastTry_StartsAgainAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await RecordTimesAsync(connectionString, "mira", Now, times: 9);

        var restarted = await RecordAsync(connectionString, "mira", Now + Duration.FromMinutes(5));

        restarted.Should().Be(new SignInFailureCount(1, Instant.FromUtc(2026, 12, 10, 12, 10)));
    }

    [Fact]
    public async Task RecordAsync_AfterTheCooldown_StartsAgainAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await RecordTimesAsync(connectionString, "mira", Now, times: 10);

        var restarted = await RecordAsync(connectionString, "mira", Now + Duration.FromMinutes(5));

        restarted.Should().Be(new SignInFailureCount(1, Instant.FromUtc(2026, 12, 10, 12, 10)));
    }

    [Fact]
    public async Task RecordAsync_ForgetsEveryExpiredCountAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await RecordAsync(connectionString, "alice", Now);
        await RecordAsync(connectionString, "ghost", Now + Duration.FromMinutes(1));

        await RecordAsync(connectionString, "mira", Now + Duration.FromMinutes(5));

        await using var db = PostgresServer.Context(connectionString);
        (await db.SignInFailures.CountAsync(Ct)).Should().Be(2);
    }

    [Fact]
    public async Task ClearAsync_ForgetsOnlyTheNamedCountsAsync()
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        foreach (var name in new[] { "mira", "mira@example.com", "alice" })
            await RecordTimesAsync(connectionString, name, Now, times: 10);

        await using (var db = PostgresServer.Context(connectionString))
            await new EfSignInFailures(db).ClearAsync(["mira", "mira@example.com"], Ct);

        var counts = new[]
        {
            (await RecordAsync(connectionString, "mira", Now)).Failures,
            (await RecordAsync(connectionString, "mira@example.com", Now)).Failures,
            (await RecordAsync(connectionString, "alice", Now)).Failures,
        };

        counts.Should().Equal(1, 1, 11);
    }
}
