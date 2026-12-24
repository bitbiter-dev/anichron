using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Testing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Anichron.Core.Tests.Unit.Data;

public sealed class UserMappingTests
{
    private static async Task<User> SaveAndReloadAsync(Glass? glass)
    {
        var ct = TestContext.Current.CancellationToken;
        var name = Guid.NewGuid().ToString();
        var id = Guid.NewGuid();
        await using (var db = AnichronDbContexts.InMemory(name))
        {
            var user = TestUsers.New(id: id, username: "mira", email: "mira@example.com");
            user.Glass = glass;
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
        }

        await using var reload = AnichronDbContexts.InMemory(name);
        return await reload.Users.SingleAsync(u => u.Id == id, ct);
    }

    [Fact]
    public async Task Glass_SurvivesASave()
        => (await SaveAndReloadAsync(new Glass(12, 0.45m))).Glass.Should().Be(new Glass(12, 0.45m));

    [Fact]
    public async Task Glass_Unset_StaysNull()
        => (await SaveAndReloadAsync(null)).Glass.Should().BeNull();

    [Fact]
    public void Glass_IsTwoNullableColumnsOnTheUsersTable()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var user = context.Model.FindEntityType(typeof(User))!;
        var glass = context.Model.FindEntityType(typeof(Glass))!;
        var blur = glass.FindProperty(nameof(Glass.Blur))!;
        var opacity = glass.FindProperty(nameof(Glass.Opacity))!;

        var users = StoreObjectIdentifier.Table("Users");

        user.FindNavigation(nameof(User.Glass))!.ForeignKey.IsRequiredDependent.Should().BeFalse();
        glass.GetTableName().Should().Be("Users");
        blur.IsColumnNullable(users).Should().BeTrue();
        opacity.IsColumnNullable(users).Should().BeTrue();
        blur.GetColumnType(users).Should().Be("integer");
        opacity.GetColumnType(users).Should().Be("numeric(3,2)");
        blur.GetColumnName(users).Should().Be("Glass_Blur");
        opacity.GetColumnName(users).Should().Be("Glass_Opacity");
    }

    [Fact]
    public void SecurityStamp_IsNoConcurrencyTokenAndTheDatabaseDefaultsItToARandomUuid()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var property = context.Model.FindEntityType(typeof(User))!.FindProperty(nameof(User.SecurityStamp))!;

        property.IsConcurrencyToken.Should().BeFalse();
        property.GetDefaultValueSql().Should().Be("gen_random_uuid()");
    }

    [Fact]
    public async Task SecurityStamp_ASettingsSaveOverAnotherContextsRenewal_SavesAndKeepsTheRenewal()
    {
        var ct = TestContext.Current.CancellationToken;
        var name = Guid.NewGuid().ToString();
        var id = Guid.NewGuid();
        var renewed = Guid.Parse("57a30000-0000-0000-0000-000000000003");
        await using (var seed = AnichronDbContexts.InMemory(name))
        {
            seed.Users.Add(TestUsers.New(id: id, username: "mira", email: "mira@example.com"));
            await seed.SaveChangesAsync(ct);
        }

        await using var stale = AnichronDbContexts.InMemory(name);
        var loaded = await stale.Users.SingleAsync(u => u.Id == id, ct);
        await using (var other = AnichronDbContexts.InMemory(name))
        {
            other.Entry(await other.Users.SingleAsync(u => u.Id == id, ct)).Property(u => u.SecurityStamp).CurrentValue = renewed;
            await other.SaveChangesAsync(ct);
        }

        loaded.Language = "de-CH";
        await stale.SaveChangesAsync(ct);

        await using var check = AnichronDbContexts.InMemory(name);
        var saved = await check.Users.SingleAsync(u => u.Id == id, ct);
        (saved.Language, saved.SecurityStamp).Should().Be(("de-CH", renewed));
    }

    [Fact]
    public void StoryYearChangeEnabled_IsARequiredBooleanColumn()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var property = context.Model.FindEntityType(typeof(User))!.FindProperty(nameof(User.StoryYearChangeEnabled))!;
        var users = StoreObjectIdentifier.Table("Users");

        property.GetColumnName(users).Should().Be("StoryYearChangeEnabled");
        property.GetColumnType(users).Should().Be("boolean");
        property.IsColumnNullable(users).Should().BeFalse();
    }

    [Fact]
    public void StoryOpeningEnabled_IsARequiredBooleanColumn()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var property = context.Model.FindEntityType(typeof(User))!.FindProperty(nameof(User.StoryOpeningEnabled))!;
        var users = StoreObjectIdentifier.Table("Users");

        property.GetColumnName(users).Should().Be("StoryOpeningEnabled");
        property.GetColumnType(users).Should().Be("boolean");
        property.IsColumnNullable(users).Should().BeFalse();
    }

    [Fact]
    public void StoryOpeningEnabled_DefaultsToOnInTheDatabase()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var property = context.Model.FindEntityType(typeof(User))!.FindProperty(nameof(User.StoryOpeningEnabled))!;

        property.GetDefaultValue(StoreObjectIdentifier.Table("Users")).Should().Be(true);
        property.Sentinel.Should().Be(true);
    }

    [Fact]
    public void StoryReactionsEnabled_IsARequiredBooleanColumn()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var property = context.Model.FindEntityType(typeof(User))!.FindProperty(nameof(User.StoryReactionsEnabled))!;
        var users = StoreObjectIdentifier.Table("Users");

        property.GetColumnName(users).Should().Be("StoryReactionsEnabled");
        property.GetColumnType(users).Should().Be("boolean");
        property.IsColumnNullable(users).Should().BeFalse();
    }

    [Fact]
    public void StoryReactionsEnabled_DefaultsToOnInTheDatabase()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var property = context.Model.FindEntityType(typeof(User))!.FindProperty(nameof(User.StoryReactionsEnabled))!;

        property.GetDefaultValue(StoreObjectIdentifier.Table("Users")).Should().Be(true);
        property.Sentinel.Should().Be(true);
    }
}
