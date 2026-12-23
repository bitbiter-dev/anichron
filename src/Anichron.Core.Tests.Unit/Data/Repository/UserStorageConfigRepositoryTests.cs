using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Tests.Unit.Data.Repository;

public sealed class UserStorageConfigRepositoryTests
{
    private static UserStorageConfig MakeConfig(Guid userId, string rootPath, bool isDisabled = false)
        => new() { Id = Guid.NewGuid(), UserId = userId, RootPath = rootPath, IsDisabled = isDisabled };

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
    // GetAllEnabledAsync
    // ==========================================================================

    [Fact]
    public async Task GetAllEnabledAsync_MixedActive_ReturnsOnlyActive()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        var active1 = MakeConfig(userId, "/a");
        var active2 = MakeConfig(userId, "/b");
        var disabled = MakeConfig(userId, "/c", isDisabled: true);
        await db.AddRangeAsync(active1, active2, disabled);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.GetAllEnabledAsync(ct);

        result.Should().HaveCount(2);
        result.Should().NotContain(c => c.Id == disabled.Id);
    }

    [Fact]
    public async Task GetAllEnabledAsync_NoneActive_ReturnsEmpty()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.StorageConfigs.Add(MakeConfig(Guid.NewGuid(), "/a", isDisabled: true));
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.GetAllEnabledAsync(ct);

        result.Should().BeEmpty();
    }

    // ==========================================================================
    // GetEnabledByUserIdAsync
    // ==========================================================================

    [Fact]
    public async Task GetEnabledByUserIdAsync_MatchingUserId_ReturnsOnlyThatUsersConfigs()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var mine = MakeConfig(userId, "/mine");
        var theirs = MakeConfig(otherUserId, "/theirs");
        await db.AddRangeAsync(mine, theirs);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.GetEnabledByUserIdAsync(userId, ct);

        result.Should().ContainSingle(c => c.Id == mine.Id);
        result.Should().NotContain(c => c.Id == theirs.Id);
    }

    [Fact]
    public async Task GetEnabledByUserIdAsync_DisabledConfigForUser_Excluded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        db.StorageConfigs.Add(MakeConfig(userId, "/archive", isDisabled: true));
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.GetEnabledByUserIdAsync(userId, ct);

        result.Should().BeEmpty();
    }

    // ==========================================================================
    // AnyEnabledByUserIdAsync
    // ==========================================================================

    [Fact]
    public async Task AnyEnabledByUserIdAsync_OneActiveConfig_ReturnsTrue()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        db.StorageConfigs.Add(MakeConfig(userId, "/mine"));
        await db.SaveChangesAsync(ct);

        var result = await new EfUserStorageConfigRepository(db).AnyEnabledByUserIdAsync(userId, ct);

        result.Should().BeTrue();
    }

    [Fact]
    public async Task AnyEnabledByUserIdAsync_NoConfig_ReturnsFalse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();

        var result = await new EfUserStorageConfigRepository(db).AnyEnabledByUserIdAsync(Guid.NewGuid(), ct);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task AnyEnabledByUserIdAsync_OnlyAnotherUsersConfig_ReturnsFalse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.StorageConfigs.Add(MakeConfig(Guid.NewGuid(), "/theirs"));
        await db.SaveChangesAsync(ct);

        var result = await new EfUserStorageConfigRepository(db).AnyEnabledByUserIdAsync(Guid.NewGuid(), ct);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task AnyEnabledByUserIdAsync_OnlyAnDisabledConfig_ReturnsFalse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userId = Guid.NewGuid();
        db.StorageConfigs.Add(MakeConfig(userId, "/archive", isDisabled: true));
        await db.SaveChangesAsync(ct);

        var result = await new EfUserStorageConfigRepository(db).AnyEnabledByUserIdAsync(userId, ct);

        result.Should().BeFalse();
    }

    [Fact]
    public void EnabledOf_FiltersOnTheUserAndTheDisabledFlagInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfUserStorageConfigRepository(db).EnabledOf(Guid.NewGuid()).ToQueryString();

        sql.Should().EndWith("WHERE s.\"UserId\" = @userId AND NOT (s.\"IsDisabled\")");
    }

    // ==========================================================================
    // ListEnabledWithOwnersAsync
    // ==========================================================================

    [Fact]
    public async Task ListEnabledWithOwnersAsync_ReturnsActiveConfigsWithOwnerNamesOrderedAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var userA = new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), Username = "alice", Email = "alice@host", PasswordHash = "x" };
        var userB = new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), Username = "bob", Email = "bob@host", PasswordHash = "x" };
        var active1 = MakeConfig(userA.Id, "/a/photos");
        var active2 = MakeConfig(userB.Id, "/b/photos");
        var active3 = MakeConfig(userA.Id, "/a/videos");
        var disabled = MakeConfig(userA.Id, "/a/archive", isDisabled: true);
        await db.AddRangeAsync(userB, active2, active3, userA, active1, disabled);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserStorageConfigRepository(db);

        var result = await repository.ListEnabledWithOwnersAsync(ct);

        result.Should().Equal(
            new EnabledConfigWithOwner(active1.Id, "/a/photos", userA.Id, "alice"),
            new EnabledConfigWithOwner(active3.Id, "/a/videos", userA.Id, "alice"),
            new EnabledConfigWithOwner(active2.Id, "/b/photos", userB.Id, "bob"));
    }

    [Fact]
    public void EnabledWithOwners_JoinsTheOwnerAndOrdersByNameThenPathInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfUserStorageConfigRepository(db).EnabledWithOwners().ToQueryString();

        sql.Should().Contain("INNER JOIN \"Users\" AS u ON s.\"UserId\" = u.\"Id\"")
           .And.Contain("WHERE NOT (s.\"IsDisabled\")")
           .And.EndWith("ORDER BY u.\"Username\", s.\"RootPath\"");
    }

    [Fact]
    public async Task ListEnabledWithOwnersAsync_NoneActive_ReturnsEmptyAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = new User { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), Username = "alice", Email = "alice@host", PasswordHash = "x" };
        db.Users.Add(user);
        db.StorageConfigs.Add(MakeConfig(user.Id, "/a/archive", isDisabled: true));
        await db.SaveChangesAsync(ct);

        var result = await new EfUserStorageConfigRepository(db).ListEnabledWithOwnersAsync(ct);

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
    // ListWithOwnersAsync, FindWithOwnerAsync
    // ==========================================================================

    private static async Task<(AssetLibrary Library, AnichronDbContext Db)> CountedLibraryAsync()
    {
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig);
        library.Asset(library.MiraConfig, type: MediaType.Video);
        library.Asset(library.MiraConfig, softDeleted: true).SoftDeleteReason = SoftDeleteReason.Missing;
        library.Asset(library.MiraArchive, softDeleted: true).SoftDeleteReason = SoftDeleteReason.Superseded;
        library.Asset(library.AliceConfig);
        return (library, new AnichronDbContext(await library.SeedAsync()));
    }

    [Fact]
    public async Task ListWithOwnersAsync_EveryConfigDisabledIncludedByOwnerThenPathWithEveryAssetCountedAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var (library, db) = await CountedLibraryAsync();
        await using var _ = db;
        (await db.StorageConfigs.SingleAsync(c => c.Id == library.MiraArchive.Id, ct)).IsRemoving = true;
        await db.SaveChangesAsync(ct);

        var rows = await new EfUserStorageConfigRepository(db).ListWithOwnersAsync(null, ct);

        rows.Should().Equal(
            new StorageConfigWithOwner(library.AliceConfig.Id, "/data/originals/alice", library.Alice.Id, "alice", false, false, 1),
            new StorageConfigWithOwner(library.MiraConfig.Id, "/data/originals/mira", library.Mira.Id, "mira", false, false, 3),
            new StorageConfigWithOwner(library.MiraArchive.Id, "/data/originals/mira-archive", library.Mira.Id, "mira", true, true, 1));
    }

    [Fact]
    public async Task ListWithOwnersAsync_Owner_ReadsOnlyThatOwnersConfigsAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var (library, db) = await CountedLibraryAsync();
        await using var _ = db;

        var rows = await new EfUserStorageConfigRepository(db).ListWithOwnersAsync(library.Alice.Id, ct);

        rows.Should().ContainSingle().Which.Id.Should().Be(library.AliceConfig.Id);
    }

    [Fact]
    public async Task FindWithOwnerAsync_ReadsTheOneConfigOrNullAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var (library, db) = await CountedLibraryAsync();
        await using var _ = db;
        var repository = new EfUserStorageConfigRepository(db);

        var found = await repository.FindWithOwnerAsync(library.MiraConfig.Id, ct);
        var missing = await repository.FindWithOwnerAsync(Guid.NewGuid(), ct);

        found.Should().Be(
            new StorageConfigWithOwner(library.MiraConfig.Id, "/data/originals/mira", library.Mira.Id, "mira", false, false, 3));
        missing.Should().BeNull();
    }

    [Fact]
    public void WithOwners_CountsSoftDeletedAssetsAndOrdersByOwnerThenPathInSql()
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = new EfUserStorageConfigRepository(db).WithOwners(db.StorageConfigs).ToQueryString();

        sql.Should().NotContain("IsSoftDeleted").And.EndWith("ORDER BY u.\"Username\", s.\"RootPath\"");
    }
}
