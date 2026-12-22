using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class StrykerLogTests
{
    [Fact]
    public void TheReTests_AreTheMutantsTheDifferDidNotReuse()
        => StrykerLog.ReTests("Incremental report:\n\tMutants:\t12 files changed\n\tResult:\t\t30 of 412 mutant result(s) are reused.\n")
            .Should().Be(382);

    [Fact]
    public void TheLineTheInstalledStrykerJSLogs_IsRead()
        => StrykerLog.ReTests(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "UiMutation", "reused-count.fixture.txt")))
            .Should().Be(2);

    [Fact]
    public void ACountInColour_IsReadWithoutIt()
        => StrykerLog.ReTests("\tResult:\t\t\u001b[93m7\u001b[39m of \u001b[1m10\u001b[22m mutant result(s) are reused.\n").Should().Be(3);

    [Fact]
    public void TheLastCount_IsTheRuns()
        => StrykerLog.ReTests("2 of 5 mutant result(s) are reused.\nthen\n1 of 9 mutant result(s) are reused.\n").Should().Be(8);

    [Fact]
    public void ARunThatLoggedNoCount_HasNone()
        => StrykerLog.ReTests("Found 412 mutants\nDone in 3 minutes.\n").Should().BeNull();
}
