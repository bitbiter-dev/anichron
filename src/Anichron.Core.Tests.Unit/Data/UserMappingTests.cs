using Anichron.Core.Domain;
using Anichron.Testing.Data;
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
            db.Users.Add(new User { Id = id, Username = "mira", Email = "mira@example.com", Glass = glass });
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
