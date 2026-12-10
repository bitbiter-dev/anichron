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
    public void UsernamePolicy_InvalidFormatMessage_StatesTheLengthBoundsAndAllowedCharacters()
        => new UsernamePolicy { MinLength = 3, MaxLength = 32 }.InvalidFormatMessage
            .Should().Be("Username must be 3–32 characters and may only contain letters, digits, underscores, and hyphens.");
}
