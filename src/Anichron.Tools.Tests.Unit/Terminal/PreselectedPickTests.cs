using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

public sealed class PreselectedPickTests
{
    [Theory]
    [InlineData(1, "\n", "b", "pick [2] ")]
    [InlineData(0, "\n", "a", "pick [1] ")]
    [InlineData(1, "1\n", "a", "pick [2] ")]
    [InlineData(1, "x\n\n", "b", "pick [2] pick [2] ")]
    [InlineData(-1, "\n1\n", "a", "pick pick ")]
    public async Task Enter_TakesThePreselectedOption_IfThereIsOne(int preselected, string typed, string picked, string asked)
    {
        await using var output = new StringWriter();
        var prompts = new Prompts(new ScriptedKeys(typed), output, TimeSpan.FromSeconds(1));

        (await prompts.PickAsync("pick", (string[])["a", "b"], preselected, option => option, TestContext.Current.CancellationToken)).Should().Be(picked);

        output.ToString().Should().Be($"  1 a\n  2 b\n{asked}");
    }
}
