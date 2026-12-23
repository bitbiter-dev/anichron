using Anichron.API.Services;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.API.Tests.Unit.Services;

public sealed class ProfileServiceTests
{
    private readonly IUserRepository users = Substitute.For<IUserRepository>();
    private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

    private ProfileService CreateTestee() => new(users, unitOfWork);

    [Theory]
    [InlineData(null, "de-CH")]
    [InlineData("de", null)]
    public async Task SetLanguageAsync_UserFound_StoresTheLanguageAndSaves(string? before, string? after)
    {
        var user = new User { Id = Guid.NewGuid(), Language = before };
        users.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => user.Language == after ? 1 : throw new InvalidOperationException("Saved before the change."));

        var found = await CreateTestee().SetLanguageAsync(user.Id, after, CancellationToken.None);

        found.Should().BeTrue();
        user.Language.Should().Be(after);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetLanguageAsync_UserGone_SavesNothing()
    {
        var found = await CreateTestee().SetLanguageAsync(Guid.NewGuid(), "de", CancellationToken.None);

        found.Should().BeFalse();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task SetYearChangeAsync_UserFound_StoresTheChoiceAndSaves(bool before, bool after)
    {
        var user = new User { Id = Guid.NewGuid(), StoryYearChangeEnabled = before };
        users.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => user.StoryYearChangeEnabled == after ? 1 : throw new InvalidOperationException("Saved before the change."));

        var found = await CreateTestee().SetYearChangeAsync(user.Id, after, CancellationToken.None);

        found.Should().BeTrue();
        user.StoryYearChangeEnabled.Should().Be(after);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task SetOpeningAsync_UserFound_StoresTheChoiceAndSaves(bool before, bool after)
    {
        var user = new User { Id = Guid.NewGuid(), StoryOpeningEnabled = before };
        users.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => user.StoryOpeningEnabled == after ? 1 : throw new InvalidOperationException("Saved before the change."));

        var found = await CreateTestee().SetOpeningAsync(user.Id, after, CancellationToken.None);

        found.Should().BeTrue();
        user.StoryOpeningEnabled.Should().Be(after);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetOpeningAsync_UserGone_SavesNothing()
    {
        var found = await CreateTestee().SetOpeningAsync(Guid.NewGuid(), false, CancellationToken.None);

        found.Should().BeFalse();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task SetReactionsAsync_UserFound_StoresTheChoiceAndSaves(bool before, bool after)
    {
        var user = new User { Id = Guid.NewGuid(), StoryReactionsEnabled = before };
        users.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => user.StoryReactionsEnabled == after ? 1 : throw new InvalidOperationException("Saved before the change."));

        var found = await CreateTestee().SetReactionsAsync(user.Id, after, CancellationToken.None);

        found.Should().BeTrue();
        user.StoryReactionsEnabled.Should().Be(after);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetReactionsAsync_UserGone_SavesNothing()
    {
        var found = await CreateTestee().SetReactionsAsync(Guid.NewGuid(), false, CancellationToken.None);

        found.Should().BeFalse();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public Task SetGlassAsync_FromUnset_StoresTheGlassAndSaves() => SetsGlassAsync(null, new Glass(12, 0.45m));

    [Fact]
    public Task SetGlassAsync_ToNull_ResetsAndSaves() => SetsGlassAsync(new Glass(12, 0.45m), null);

    [Fact]
    public Task SetGlassAsync_OverAnother_ReplacesItAndSaves() => SetsGlassAsync(new Glass(12, 0.45m), new Glass(3, 0.9m));

    private async Task SetsGlassAsync(Glass? before, Glass? after)
    {
        var user = new User { Id = Guid.NewGuid(), Glass = before };
        users.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => user.Glass == after ? 1 : throw new InvalidOperationException("Saved before the change."));

        var found = await CreateTestee().SetGlassAsync(user.Id, after, CancellationToken.None);

        found.Should().BeTrue();
        user.Glass.Should().Be(after);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetGlassAsync_UserGone_SavesNothing()
    {
        var found = await CreateTestee().SetGlassAsync(Guid.NewGuid(), new Glass(10, 0.3m), CancellationToken.None);

        found.Should().BeFalse();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetYearChangeAsync_UserGone_SavesNothing()
    {
        var found = await CreateTestee().SetYearChangeAsync(Guid.NewGuid(), false, CancellationToken.None);

        found.Should().BeFalse();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetLanguageAsync_SaveLosesToAConcurrentRenewal_SetsItOnTheReloadedUser()
    {
        var userId = Guid.NewGuid();
        var stale = new User { Id = userId };
        var reloaded = new User { Id = userId };
        users.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(stale, reloaded);
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => throw new DbUpdateConcurrencyException(), _ => 1);

        var found = await CreateTestee().SetLanguageAsync(userId, "de-CH", CancellationToken.None);

        found.Should().BeTrue();
        reloaded.Language.Should().Be("de-CH");
        Received.InOrder(() =>
        {
            _ = users.FindByIdAsync(userId, Arg.Any<CancellationToken>());
            _ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
            unitOfWork.DiscardTracked();
            _ = users.FindByIdAsync(userId, Arg.Any<CancellationToken>());
            _ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }
}
