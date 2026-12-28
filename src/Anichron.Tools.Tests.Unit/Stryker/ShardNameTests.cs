using Anichron.Tools.Stryker;

namespace Anichron.Tools.Tests.Unit.Stryker;

public sealed class ShardNameTests
{
    [Fact]
    public void APart_SaysWhichShardOfHowMany() => ShardName.Part(2, 13).Should().Be("2 of 13");

    [Theory]
    [InlineData("Anichron.Core (1 of 2)", "Anichron.Core")]
    [InlineData("Anichron.Core (12 of 13)", "Anichron.Core")]
    [InlineData("Anichron.Core", null)]
    [InlineData("Anichron.Core (changed tests)", null)]
    [InlineData("Anichron.Core (1 of 2) again", null)]
    [InlineData(" (1 of 2)", null)]
    public void AShardsName_GivesItsRun_AndAnyOtherNone(string name, string? run) => ShardName.RunOf(name).Should().Be(run);
}
