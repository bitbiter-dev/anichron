using Anichron.Core.Domain;

namespace Anichron.Core.Tests.Unit.Domain;

public sealed class UserTests
{
    [Fact]
    public void New_HasTheStoryYearTransitionOn()
        => new User().StoryYearTransitionEnabled.Should().BeTrue();
}
