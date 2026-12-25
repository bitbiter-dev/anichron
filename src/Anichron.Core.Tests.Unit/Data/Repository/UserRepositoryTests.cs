using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Testing.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Tests.Unit.Data.Repository;

public sealed class UserRepositoryTests
{
    private static User MakeUser(string username = "alice", string email = "alice@example.com")
        => TestUsers.New(
            id: Guid.NewGuid(),
            username: username,
            email: email,
            passwordHash: "hash");

    // ==========================================================================
    // FindAccessAsync
    // ==========================================================================

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task FindAccessAsync_KnownUser_ReturnsTheStampAndTheFlags(bool isAdmin, bool mustChangePassword)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = TestUsers.New(
            id: Guid.NewGuid(), username: "alice", email: "alice@example.com", passwordHash: "hash",
            isAdmin: isAdmin, mustChangePassword: mustChangePassword);
        db.Users.AddRange(MakeUser("bob", "bob@example.com"), user);
        db.Entry(user).Property(u => u.SecurityStamp).CurrentValue = Guid.Parse("57a30000-0000-0000-0000-000000000001");
        await db.SaveChangesAsync(ct);

        var access = await new EfUserRepository(db).FindAccessAsync(user.Id, ct);

        access.Should().Be(new UserAccess(Guid.Parse("57a30000-0000-0000-0000-000000000001"), isAdmin, mustChangePassword));
    }

    [Fact]
    public async Task FindAccessAsync_NoSuchUser_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.Users.Add(MakeUser());
        await db.SaveChangesAsync(ct);

        var access = await new EfUserRepository(db).FindAccessAsync(Guid.NewGuid(), ct);

        access.Should().BeNull();
    }

    [Fact]
    public async Task FindAccessAsync_ChangedByAnotherContext_ReadsTheChangeInsteadOfTheTrackedUser()
    {
        var ct = TestContext.Current.CancellationToken;
        var name = Guid.NewGuid().ToString();
        var user = MakeUser();
        await using var db = AnichronDbContexts.InMemory(name);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserRepository(db);
        await repository.FindAccessAsync(user.Id, ct);

        await using (var other = AnichronDbContexts.InMemory(name))
        {
            var changed = await other.Users.SingleAsync(u => u.Id == user.Id, ct);
            other.Entry(changed).Property(u => u.SecurityStamp).CurrentValue = Guid.Parse("57a30000-0000-0000-0000-000000000002");
            changed.IsAdmin = true;
            changed.MustChangePassword = true;
            await other.SaveChangesAsync(ct);
        }

        var access = await repository.FindAccessAsync(user.Id, ct);

        access.Should().Be(new UserAccess(Guid.Parse("57a30000-0000-0000-0000-000000000002"), IsAdmin: true, MustChangePassword: true));
    }

    // ==========================================================================
    // GetAllAsync
    // ==========================================================================

    [Fact]
    public async Task GetAllAsync_NoUsers_ReturnsEmptyList()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var repository = new EfUserRepository(db);

        var result = await repository.GetAllAsync(ct);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAllAsync_WithUsers_ReturnsAllUsers()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user1 = MakeUser("alice", "alice@example.com");
        var user2 = MakeUser("bob", "bob@example.com");
        await db.AddRangeAsync(user1, user2);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserRepository(db);

        var result = await repository.GetAllAsync(ct);

        result.Should().HaveCount(2);
        result.Should().Contain(u => u.Id == user1.Id);
        result.Should().Contain(u => u.Id == user2.Id);
    }

    [Fact]
    public async Task GetAllAsync_OrdersByUsername()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        await db.AddRangeAsync(
            MakeUser("carol", "carol@example.com"),
            MakeUser("Bob", "bob@example.com"),
            MakeUser("alice", "alice@example.com"));
        await db.SaveChangesAsync(ct);
        var repository = new EfUserRepository(db);

        var result = await repository.GetAllAsync(ct);

        result.Select(u => u.Email).Should().Equal("alice@example.com", "bob@example.com", "carol@example.com");
    }

    [Fact]
    public async Task GetAllAsync_IncludesStorageConfigs()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = MakeUser();
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        var config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = user.Id, RootPath = "/data/originals/mira" };
        db.StorageConfigs.Add(config);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserRepository(db);

        var result = await repository.GetAllAsync(ct);

        result.Should().ContainSingle().Which.StorageConfigs.Should().ContainSingle(c => c.Id == config.Id);
    }

    // ==========================================================================
    // FindByIdWithConfigsAsync
    // ==========================================================================

    [Fact]
    public async Task FindByIdWithConfigsAsync_UserExists_ReturnsUser()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = MakeUser();
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserRepository(db);

        var result = await repository.FindByIdWithConfigsAsync(user.Id, ct);

        result.Should().NotBeNull();
        result.Id.Should().Be(user.Id);
    }

    [Fact]
    public async Task FindByIdWithConfigsAsync_UserNotFound_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var repository = new EfUserRepository(db);

        var result = await repository.FindByIdWithConfigsAsync(Guid.NewGuid(), ct);

        result.Should().BeNull();
    }

    [Fact]
    public async Task FindByIdWithConfigsAsync_IncludesStorageConfigs()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = MakeUser();
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        var config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = user.Id, RootPath = "/data/originals/mira" };
        db.StorageConfigs.Add(config);
        await db.SaveChangesAsync(ct);
        var repository = new EfUserRepository(db);

        var result = await repository.FindByIdWithConfigsAsync(user.Id, ct);

        result!.StorageConfigs.Should().ContainSingle(c => c.Id == config.Id);
    }

    // ==========================================================================
    // AnyAsync
    // ==========================================================================

    [Fact]
    public async Task AnyAsync_NoUsers_ReturnsFalse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var result = await new EfUserRepository(db).AnyAsync(ct);
        result.Should().BeFalse();
    }

    [Fact]
    public async Task AnyAsync_UsersExist_ReturnsTrue()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.Users.Add(MakeUser());
        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).AnyAsync(ct);
        result.Should().BeTrue();
    }

    // ==========================================================================
    // AnyByUsernameAsync
    // ==========================================================================

    [Fact]
    public async Task AnyByUsernameAsync_UsernameExists_ReturnsTrue()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.Users.Add(MakeUser("alice", "alice@example.com"));
        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).AnyByUsernameAsync("alice", ct);
        result.Should().BeTrue();
    }

    [Fact]
    public async Task AnyByUsernameAsync_UsernameDoesNotExist_ReturnsFalse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var result = await new EfUserRepository(db).AnyByUsernameAsync("nobody", ct);
        result.Should().BeFalse();
    }

    // ==========================================================================
    // AnyByEmailAsync
    // ==========================================================================

    [Fact]
    public async Task AnyByEmailAsync_EmailExists_ReturnsTrue()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.Users.Add(MakeUser("alice", "alice@example.com"));
        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).AnyByEmailAsync("alice@example.com", ct);
        result.Should().BeTrue();
    }

    [Fact]
    public async Task AnyByEmailAsync_EmailDoesNotExist_ReturnsFalse()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var result = await new EfUserRepository(db).AnyByEmailAsync("nobody@example.com", ct);
        result.Should().BeFalse();
    }

    // ==========================================================================
    // FindByIdAsync
    // ==========================================================================

    [Fact]
    public async Task FindByIdAsync_ExistingId_ReturnsUser()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = MakeUser();
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).FindByIdAsync(user.Id, ct);
        result.Should().NotBeNull();
        result.Id.Should().Be(user.Id);
    }

    [Fact]
    public async Task FindByIdAsync_UnknownId_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var result = await new EfUserRepository(db).FindByIdAsync(Guid.NewGuid(), ct);
        result.Should().BeNull();
    }

    // ==========================================================================
    // FindByCredentialAsync
    // ==========================================================================

    [Fact]
    public async Task FindByCredentialAsync_ByUsername_ReturnsUser()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = MakeUser("alice", "alice@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).FindByCredentialAsync("alice", ct);
        result.Should().NotBeNull();
        result.Id.Should().Be(user.Id);
    }

    [Fact]
    public async Task FindByCredentialAsync_ByEmail_ReturnsUser()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = MakeUser("alice", "alice@example.com");
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).FindByCredentialAsync("alice@example.com", ct);
        result.Should().NotBeNull();
        result.Id.Should().Be(user.Id);
    }

    [Fact]
    public async Task FindByCredentialAsync_NoMatch_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var result = await new EfUserRepository(db).FindByCredentialAsync("nobody", ct);
        result.Should().BeNull();
    }

    // ==========================================================================
    // FindByUsernameAsync
    // ==========================================================================

    [Fact]
    public async Task FindByUsernameAsync_AdminExists_ReturnsUser()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var admin = MakeUser("admin", "admin@example.com");
        admin.IsAdmin = true;
        db.Users.Add(admin);
        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).FindByUsernameAsync("admin", ct);
        result.Should().NotBeNull();
        result.Id.Should().Be(admin.Id);
    }

    [Fact]
    public async Task FindByUsernameAsync_NonAdminWithUsername_ReturnsUser()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var alice = MakeUser("alice", "alice@example.com");
        db.Users.Add(alice);
        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).FindByUsernameAsync("alice", ct);
        result.Should().NotBeNull();
        result.Id.Should().Be(alice.Id);
    }

    [Fact]
    public async Task FindByUsernameAsync_AnotherUsersEmail_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        db.Users.Add(MakeUser("alice", "alice@example.com"));
        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).FindByUsernameAsync("alice@example.com", ct);
        result.Should().BeNull();
    }

    [Fact]
    public async Task FindByUsernameAsync_NoMatch_ReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var result = await new EfUserRepository(db).FindByUsernameAsync("nobody", ct);
        result.Should().BeNull();
    }

    // ==========================================================================
    // FindAdminsAsync
    // ==========================================================================

    [Fact]
    public async Task FindAdminsAsync_ReturnsOnlyAdmins()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var admin = MakeUser("admin", "admin@example.com");
        admin.IsAdmin = true;
        var regular = MakeUser("alice", "alice@example.com");
        await db.Users.AddRangeAsync(admin, regular);
        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).FindAdminsAsync(10, ct);
        result.Should().ContainSingle(u => u.Id == admin.Id);
    }

    [Fact]
    public async Task FindAdminsAsync_RespectsTakeLimit()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        for (var i = 0; i < 5; i++)
        {
            var admin = MakeUser($"admin{i}", $"admin{i}@example.com");
            admin.IsAdmin = true;
            db.Users.Add(admin);
        }

        await db.SaveChangesAsync(ct);
        var result = await new EfUserRepository(db).FindAdminsAsync(3, ct);
        result.Should().HaveCount(3);
    }

    // ==========================================================================
    // Add
    // ==========================================================================

    [Fact]
    public async Task Add_AddsUserToContext()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        var user = MakeUser();
        var repository = new EfUserRepository(db);
        repository.Add(user);
        await db.SaveChangesAsync(ct);
        var found = await repository.FindByIdAsync(user.Id, ct);
        found.Should().NotBeNull();
    }

    // ==========================================================================
    // Identity normalization
    // ==========================================================================

    [Fact]
    public async Task Add_UnnormalizedIdentity_IsStoredTrimmedAndLowercased()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = AnichronDbContexts.InMemory();
        new EfUserRepository(db).Add(MakeUser(" Bob ", " Bob@Example.COM "));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var stored = await db.Users.AsNoTracking().SingleAsync(ct);

        stored.Username.Should().Be("bob");
        stored.Email.Should().Be("bob@example.com");
    }

    // ==========================================================================
    // CountAssetsAsync
    // ==========================================================================

    [Fact]
    public async Task CountAssetsAsync_CountsEveryAssetOfEveryConfig_SoftDeletedIncluded()
    {
        var ct = TestContext.Current.CancellationToken;
        var library = new AssetLibrary();
        library.Asset(library.MiraConfig);
        library.Asset(library.MiraConfig, type: MediaType.Video);
        library.Asset(library.MiraArchive);
        var missing = library.Asset(library.MiraConfig, softDeleted: true);
        missing.SoftDeleteReason = SoftDeleteReason.Missing;
        var superseded = library.Asset(library.MiraArchive, softDeleted: true);
        superseded.SoftDeleteReason = SoftDeleteReason.Superseded;
        library.Asset(library.AliceConfig);
        await using var db = new AnichronDbContext(await library.SeedAsync());
        var repository = new EfUserRepository(db);

        var count = await repository.CountAssetsAsync(library.Mira.Id, ct);

        count.Should().Be(5);
    }

    [Fact]
    public async Task CountAssetsAsync_UserWithoutAssets_IsZero()
    {
        var ct = TestContext.Current.CancellationToken;
        var library = new AssetLibrary();
        library.Asset(library.AliceConfig);
        await using var db = new AnichronDbContext(await library.SeedAsync());
        var repository = new EfUserRepository(db);

        var count = await repository.CountAssetsAsync(library.Mira.Id, ct);

        count.Should().Be(0);
    }

    [Theory]
    [InlineData(" BOB ")]
    public void UsernameComparison_UnnormalizedInput_SendsNormalizedValue(string credential)
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = db.Users.Where(u => u.Username == credential).ToQueryString();

        sql.Should().Contain("'bob'").And.NotContain("BOB");
    }

    [Theory]
    [InlineData("Bob@Example.COM ")]
    public void EmailComparison_UnnormalizedInput_SendsNormalizedValue(string credential)
    {
        using var db = AnichronDbContexts.NpgsqlModel();

        var sql = db.Users.Where(u => u.Email == credential).ToQueryString();

        sql.Should().Contain("'bob@example.com'").And.NotContain("Example");
    }
}
