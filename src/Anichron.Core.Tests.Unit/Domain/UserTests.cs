using Anichron.Core.Domain;

namespace Anichron.Core.Tests.Unit.Domain;

public sealed class UserTests
{
    [Fact]
    public void New_HasTheStoryOpeningOn()
        => new User().StoryOpeningEnabled.Should().BeTrue();

    [Fact]
    public void New_HasTheStoryReactionsOn()
        => new User().StoryReactionsEnabled.Should().BeTrue();

    [Fact]
    public void New_HasTheStoryYearChangeOn()
        => new User().StoryYearChangeEnabled.Should().BeTrue();
}
