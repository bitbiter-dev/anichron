using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Testing.Domain;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Data.Repository;

public sealed class RefreshTokenRepositoryTests
{
    private static readonly Instant Epoch = Instant.FromUtc(2024, 1, 1, 0, 0);

    private static User MakeUser(string username = "alice")
        => TestUsers.New(id: Guid.NewGuid(), username: username, email: $"{username}@example.com", passwordHash: "hash");

    private static RefreshToken MakeToken(Guid userId, string hash = "abc", Instant? revokedAt = null)
        => new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = hash,
            CreatedAt = Epoch,
            ExpiresAt = Epoch + Duration.FromDays(30),
            RevokedAt = revokedAt,
        };

    // ==========================================================================
    // FindUserIdByHashAsync
    // ==========================================================================

    [Fact]
    public async Task FindUserIdByHashAsync_KnownHash_ReturnsItsUserWithoutTrackingTheToken()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var owner = MakeUser();
        var other = MakeUser("mira");
        db.Users.AddRange(owner, other);
        db.RefreshTokens.AddRange(MakeToken(other.Id, "tok0"), MakeToken(owner.Id, "tok1"));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var result = await new EfRefreshTokenRepository(db).FindUserIdByHashAsync("tok1", ct);

        result.Should().Be(owner.Id);
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task FindUserIdByHashAsync_UnknownHash_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = MakeUser();
        db.Users.Add(user);
        db.RefreshTokens.Add(MakeToken(user.Id, "tok1"));
        await db.SaveChangesAsync(ct);

        var result = await new EfRefreshTokenRepository(db).FindUserIdByHashAsync("nope", ct);

        result.Should().BeNull();
    }

    // ==========================================================================
    // FindByHashAsync
    // ==========================================================================

    [Fact]
    public async Task FindByHashAsync_KnownHash_ReturnsToken()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = MakeUser();
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        var token = MakeToken(user.Id, "tok2");
        db.RefreshTokens.Add(token);
        await db.SaveChangesAsync(ct);

        var result = await new EfRefreshTokenRepository(db).FindByHashAsync("tok2", ct);

        result.Should().NotBeNull();
        result.Id.Should().Be(token.Id);
    }

    [Fact]
    public async Task FindByHashAsync_RotatedToken_TracksItsSuccessorForTheSave()
    {
        var ct = TestContext.Current.CancellationToken;
        var name = Guid.NewGuid().ToString();
        var user = MakeUser();
        var successor = MakeToken(user.Id, "next");
        var rotated = MakeToken(user.Id, "rotated", revokedAt: Epoch);
        rotated.ReplacedById = successor.Id;
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.Users.Add(user);
            seed.RefreshTokens.AddRange(successor, rotated);
            await seed.SaveChangesAsync(ct);
        }

        await using (var db = AnichronDbContexts.InMemory(name))
        {
            var found = await new EfRefreshTokenRepository(db).FindByHashAsync("rotated", ct);
            found!.ReplacedBy!.RevokedAt = Epoch + Duration.FromSeconds(5);
            await db.SaveChangesAsync(ct);
        }

        await using var check = AnichronDbContexts.InMemory(name);
        (await check.RefreshTokens.SingleAsync(t => t.Id == successor.Id, ct)).RevokedAt.Should().Be(Epoch + Duration.FromSeconds(5));
    }

    [Fact]
    public async Task FindByHashAsync_UnknownHash_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();

        var result = await new EfRefreshTokenRepository(db).FindByHashAsync("nope", ct);

        result.Should().BeNull();
    }

    // ==========================================================================
    // Add
    // ==========================================================================

    [Fact]
    public async Task Add_AddsTokenToContext()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = MakeUser();
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        var token = MakeToken(user.Id, "tok3");
        var repository = new EfRefreshTokenRepository(db);

        repository.Add(token);
        await db.SaveChangesAsync(ct);

        var found = await repository.FindByHashAsync("tok3", ct);
        found.Should().NotBeNull();
    }
}
