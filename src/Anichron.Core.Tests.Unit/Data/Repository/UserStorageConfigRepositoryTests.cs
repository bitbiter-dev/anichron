using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Tests.Unit.Data.Repository;

public sealed class UserStorageConfigRepositoryTests
{
    private static UserStorageConfig MakeConfig(Guid userId, string rootPath, bool isActive = true)
        => new() { Id = Guid.NewGuid(), UserId = userId, RootPath = rootPath, IsActive = isActive };

    // ==========================================================================
    // FindByRootPathAsync
    // ==========================================================================

    [Fact]
    public async Task FindByRootPathAsync_MatchingRootPath_ReturnsConfig()
    {
        // Note: InMemory string comparison is case-insensitive; real Postgres text is case-sensitive.
        // The exact-case match tested here is correct for both providers.
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var config = MakeConfig(Guid.NewGuid(), "/data/originals/mira/photos");
        db.StorageConfigs.Add(config);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.FindByRootPathAsync("/data/originals/mira/photos", ct);

        result.Should().NotBeNull();
        result.Id.Should().Be(config.Id);
    }

    [Fact]
    public async Task FindByRootPathAsync_NoMatch_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.StorageConfigs.Add(MakeConfig(Guid.NewGuid(), "/data/originals/mira/photos"));
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.FindByRootPathAsync("/data/originals/mira/videos", ct);

        result.Should().BeNull();
    }

    [Fact]
    public async Task FindByRootPathAsync_PartialPath_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.StorageConfigs.Add(MakeConfig(Guid.NewGuid(), "/data/originals/mira/photos"));
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.FindByRootPathAsync("/data/originals/mira", ct);

        result.Should().BeNull();
    }

    // ==========================================================================
    // GetAllActiveAsync
    // ==========================================================================

    [Fact]
    public async Task GetAllActiveAsync_MixedActive_ReturnsOnlyActive()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        var active1 = MakeConfig(userId, "/a", isActive: true);
        var active2 = MakeConfig(userId, "/b", isActive: true);
        var inactive = MakeConfig(userId, "/c", isActive: false);
        await db.AddRangeAsync(active1, active2, inactive);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.GetAllActiveAsync(ct);

        result.Should().HaveCount(2);
        result.Should().NotContain(c => c.Id == inactive.Id);
    }

    [Fact]
    public async Task GetAllActiveAsync_NoneActive_ReturnsEmpty()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.StorageConfigs.Add(MakeConfig(Guid.NewGuid(), "/a", isActive: false));
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.GetAllActiveAsync(ct);

        result.Should().BeEmpty();
    }

    // ==========================================================================
    // GetActiveByUserIdAsync
    // ==========================================================================

    [Fact]
    public async Task GetActiveByUserIdAsync_MatchingUserId_ReturnsOnlyThatUsersConfigs()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var mine = MakeConfig(userId, "/mine", isActive: true);
        var theirs = MakeConfig(otherUserId, "/theirs", isActive: true);
        await db.AddRangeAsync(mine, theirs);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.GetActiveByUserIdAsync(userId, ct);

        result.Should().ContainSingle(c => c.Id == mine.Id);
        result.Should().NotContain(c => c.Id == theirs.Id);
    }

    [Fact]
    public async Task GetActiveByUserIdAsync_InactiveConfigForUser_Excluded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        db.StorageConfigs.Add(MakeConfig(userId, "/archive", isActive: false));
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.GetActiveByUserIdAsync(userId, ct);

        result.Should().BeEmpty();
    }

    // ==========================================================================
    // AnyActiveByUserIdAsync
    // ==========================================================================

    [Fact]
    public async Task AnyActiveByUserIdAsync_OneActiveConfig_ReturnsTrue()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        db.StorageConfigs.Add(MakeConfig(userId, "/mine"));
        await db.SaveChangesAsync(ct);

        var result = await new EfUserStorageConfigRepository(db).AnyActiveByUserIdAsync(userId, ct);

        result.Should().BeTrue();
    }

    [Fact]
    public async Task AnyActiveByUserIdAsync_NoConfig_ReturnsFalse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();

        var result = await new EfUserStorageConfigRepository(db).AnyActiveByUserIdAsync(Guid.NewGuid(), ct);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task AnyActiveByUserIdAsync_OnlyAnotherUsersConfig_ReturnsFalse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.StorageConfigs.Add(MakeConfig(Guid.NewGuid(), "/theirs"));
        await db.SaveChangesAsync(ct);

        var result = await new EfUserStorageConfigRepository(db).AnyActiveByUserIdAsync(Guid.NewGuid(), ct);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task AnyActiveByUserIdAsync_OnlyAnInactiveConfig_ReturnsFalse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        db.StorageConfigs.Add(MakeConfig(userId, "/archive", isActive: false));
        await db.SaveChangesAsync(ct);

        var result = await new EfUserStorageConfigRepository(db).AnyActiveByUserIdAsync(userId, ct);

        result.Should().BeFalse();
    }

    [Fact]
    public void ActiveOf_FiltersOnTheUserAndTheActiveFlagInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfUserStorageConfigRepository(db).ActiveOf(Guid.NewGuid()).ToQueryString();

        sql.Should().EndWith("WHERE s.\"UserId\" = @userId AND s.\"IsActive\"");
    }

    // ==========================================================================
    // ListActiveWithOwnersAsync
    // ==========================================================================

    [Fact]
    public async Task ListActiveWithOwnersAsync_ReturnsActiveConfigsWithOwnerNamesOrderedAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userA = new User { Id = Guid.NewGuid(), Username = "alice", Email = "alice@host", PasswordHash = "x" };
        var userB = new User { Id = Guid.NewGuid(), Username = "bob", Email = "bob@host", PasswordHash = "x" };
        var active1 = MakeConfig(userA.Id, "/a/photos");
        var active2 = MakeConfig(userB.Id, "/b/photos");
        var active3 = MakeConfig(userA.Id, "/a/videos");
        var inactive = MakeConfig(userA.Id, "/a/archive", isActive: false);
        await db.AddRangeAsync(userB, active2, active3, userA, active1, inactive);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.ListActiveWithOwnersAsync(ct);

        result.Should().Equal(
            new ActiveConfigWithOwner(active1.Id, "/a/photos", userA.Id, "alice"),
            new ActiveConfigWithOwner(active3.Id, "/a/videos", userA.Id, "alice"),
            new ActiveConfigWithOwner(active2.Id, "/b/photos", userB.Id, "bob"));
    }

    [Fact]
    public void ActiveWithOwners_JoinsTheOwnerAndOrdersByNameThenPathInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfUserStorageConfigRepository(db).ActiveWithOwners().ToQueryString();

        sql.Should().Contain("INNER JOIN \"Users\" AS u ON s.\"UserId\" = u.\"Id\"")
           .And.Contain("WHERE s.\"IsActive\"")
           .And.EndWith("ORDER BY u.\"Username\", s.\"RootPath\"");
    }

    [Fact]
    public async Task ListActiveWithOwnersAsync_NoneActive_ReturnsEmptyAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = new User { Id = Guid.NewGuid(), Username = "alice", Email = "alice@host", PasswordHash = "x" };
        db.Users.Add(user);
        db.StorageConfigs.Add(MakeConfig(user.Id, "/a/archive", isActive: false));
        await db.SaveChangesAsync(ct);

        var result = await new EfUserStorageConfigRepository(db).ListActiveWithOwnersAsync(ct);

        result.Should().BeEmpty();
    }

    // ==========================================================================
    // Add
    // ==========================================================================

    [Fact]
    public async Task Add_Config_AppearsInSubsequentQuery()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var repository = new EfUserStorageConfigRepository(db);
        var config = MakeConfig(Guid.NewGuid(), "/new/path");

        repository.Add(config);
        await db.SaveChangesAsync(ct);

        var found = await repository.FindByRootPathAsync("/new/path", ct);
        found.Should().NotBeNull();
        found.Id.Should().Be(config.Id);
    }

    // ==========================================================================
    // FindByIdAsync
    // ==========================================================================

    [Fact]
    public async Task FindByIdAsync_MatchingId_ReturnsConfig()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var config = MakeConfig(Guid.NewGuid(), "/data/originals/mira/photos");
        db.StorageConfigs.Add(config);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.FindByIdAsync(config.Id, ct);

        result.Should().NotBeNull();
        result.Id.Should().Be(config.Id);
    }

    [Fact]
    public async Task FindByIdAsync_NoMatch_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.StorageConfigs.Add(MakeConfig(Guid.NewGuid(), "/data/originals/mira/photos"));
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.FindByIdAsync(Guid.NewGuid(), ct);

        result.Should().BeNull();
    }

    // ==========================================================================
    // GetByUserIdAsync
    // ==========================================================================

    [Fact]
    public async Task GetByUserIdAsync_ReturnsAllConfigsForUser_IncludingInactive()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        var active = MakeConfig(userId, "/active", isActive: true);
        var inactive = MakeConfig(userId, "/inactive", isActive: false);
        var otherUser = MakeConfig(Guid.NewGuid(), "/other", isActive: true);
        await db.AddRangeAsync(active, inactive, otherUser);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.GetByUserIdAsync(userId, ct);

        result.Should().HaveCount(2);
        result.Should().Contain(c => c.Id == active.Id);
        result.Should().Contain(c => c.Id == inactive.Id);
        result.Should().NotContain(c => c.Id == otherUser.Id);
    }

    [Fact]
    public async Task GetByUserIdAsync_NoConfigs_ReturnsEmpty()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.GetByUserIdAsync(Guid.NewGuid(), ct);

        result.Should().BeEmpty();
    }

    // ==========================================================================
    // Remove
    // ==========================================================================

    [Fact]
    public async Task Remove_Config_DisappearsFromSubsequentQuery()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var config = MakeConfig(Guid.NewGuid(), "/to-remove");
        db.StorageConfigs.Add(config);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        repository.Remove(config);
        await db.SaveChangesAsync(ct);

        var found = await repository.FindByIdAsync(config.Id, ct);
        found.Should().BeNull();
    }
}
