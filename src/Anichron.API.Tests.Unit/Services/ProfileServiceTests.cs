using Anichron.API.Services;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;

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
    public async Task SetYearTransitionAsync_UserFound_StoresTheChoiceAndSaves(bool before, bool after)
    {
        var user = new User { Id = Guid.NewGuid(), StoryYearTransitionEnabled = before };
        users.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => user.StoryYearTransitionEnabled == after ? 1 : throw new InvalidOperationException("Saved before the change."));

        var found = await CreateTestee().SetYearTransitionAsync(user.Id, after, CancellationToken.None);

        found.Should().BeTrue();
        user.StoryYearTransitionEnabled.Should().Be(after);
        await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetYearTransitionAsync_UserGone_SavesNothing()
    {
        var found = await CreateTestee().SetYearTransitionAsync(Guid.NewGuid(), false, CancellationToken.None);

        found.Should().BeFalse();
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
