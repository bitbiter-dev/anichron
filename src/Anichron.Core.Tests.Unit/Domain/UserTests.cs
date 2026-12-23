using Anichron.Core.Domain;

namespace Anichron.Core.Tests.Unit.Domain;

public sealed class UserTests
{
    [Fact]
    public void New_HasTheStoryOpeningOn()
        => new User { SecurityStamp = Guid.Empty }.StoryOpeningEnabled.Should().BeTrue();

    [Fact]
    public void New_HasTheStoryReactionsOn()
        => new User { SecurityStamp = Guid.Empty }.StoryReactionsEnabled.Should().BeTrue();

    [Fact]
    public void New_HasTheStoryYearChangeOn()
        => new User { SecurityStamp = Guid.Empty }.StoryYearChangeEnabled.Should().BeTrue();
}
