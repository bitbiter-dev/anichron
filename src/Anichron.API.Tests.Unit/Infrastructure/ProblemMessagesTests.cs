using Anichron.API.Infrastructure;
using Anichron.API.Settings;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class ProblemMessagesTests
{
    [Fact]
    public void SignInCooldown_OneSecond_IsSingular()
        => ProblemMessages.SignInCooldown(1)
            .Should().Be("Too many wrong sign-ins with this name. Please try again in 1 second.");

    [Fact]
    public void SignInCooldown_SeveralSeconds_IsPlural()
        => ProblemMessages.SignInCooldown(2)
            .Should().Be("Too many wrong sign-ins with this name. Please try again in 2 seconds.");

    [Fact]
    public void InvalidCredentials_TriesNotCounted_SaysOnlyTheyAreWrong()
        => ProblemMessages.InvalidCredentials(null).Should().Be("The username, email, or password is incorrect.");

    [Fact]
    public void InvalidCredentials_OneTryLeft_IsSingular()
        => ProblemMessages.InvalidCredentials(1)
            .Should().Be("The username, email, or password is incorrect. 1 try left before a wait.");

    [Fact]
    public void InvalidCredentials_SeveralTriesLeft_IsPlural()
        => ProblemMessages.InvalidCredentials(2)
            .Should().Be("The username, email, or password is incorrect. 2 tries left before a wait.");

    [Fact]
    public void UsernamePolicy_InvalidFormatMessage_StatesTheLengthBoundsAndAllowedCharacters()
        => new UsernamePolicy { MinLength = 3, MaxLength = 32 }.InvalidFormatMessage
            .Should().Be("Username must be 3–32 characters and may only contain letters, digits, underscores, and hyphens.");
}
