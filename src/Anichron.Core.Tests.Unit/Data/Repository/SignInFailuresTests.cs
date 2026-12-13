using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Data.Repository;

public sealed class SignInFailuresTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 10, 12, 0);

    private static byte[] MiraHash => Convert.FromHexString("3c38aafb0579dafe18bb584dce2786ccaab6835245f2979af4bb7dd2b6b90775");

    private static async Task<Duration?> FindCooldownAsync(string name, params SignInFailure[] rows)
    {
        await using var db = AnichronDbContexts.InMemory();
        db.SignInFailures.AddRange(rows);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return await new EfSignInFailures(db).FindCooldownAsync(name, Now, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FindCooldownAsync_TheLastAllowedTryCounted_IsTheTimeLeft()
    {
        var left = await FindCooldownAsync("mira", new SignInFailure { NameHash = MiraHash, Failures = 10, ExpiresAt = Now + Duration.FromSeconds(42) });

        left.Should().Be(Duration.FromSeconds(42));
    }

    [Fact]
    public async Task FindCooldownAsync_TheNameAsTyped_FindsItsNormalisedCount()
    {
        var left = await FindCooldownAsync(" Mira ", new SignInFailure { NameHash = MiraHash, Failures = 10, ExpiresAt = Now + Duration.FromSeconds(42) });

        left.Should().Be(Duration.FromSeconds(42));
    }

    [Fact]
    public async Task FindCooldownAsync_FewerTries_IsNone()
    {
        var left = await FindCooldownAsync("mira", new SignInFailure { NameHash = MiraHash, Failures = 9, ExpiresAt = Now + Duration.FromSeconds(42) });

        left.Should().BeNull();
    }

    [Fact]
    public async Task FindCooldownAsync_ACooldownEndingNow_IsNone()
    {
        var left = await FindCooldownAsync("mira", new SignInFailure { NameHash = MiraHash, Failures = 10, ExpiresAt = Now });

        left.Should().BeNull();
    }

    [Fact]
    public async Task FindCooldownAsync_AnotherNamesCooldown_IsNone()
    {
        var left = await FindCooldownAsync(
            "alice", new SignInFailure { NameHash = MiraHash, Failures = 10, ExpiresAt = Now + Duration.FromSeconds(42) });

        left.Should().BeNull();
    }
}
