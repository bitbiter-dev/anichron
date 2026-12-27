using Anichron.Tools.Stryker.Runs;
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

    [Theory]
    [InlineData("failed", "failed tests", "a page > shows its title", "a burst opens")]
    [InlineData("timeout", "time limit")]
    [InlineData("error", "error outside a test")]
    public void TheFailureTheInstalledStrykerJSLogs_IsReadWithItsKindAndTests(string fixture, string kind, params string[] tests)
        => StrykerLog.FailureOfInitialRun(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "UiMutation", $"initial-run-{fixture}.fixture.txt")), 42)
            .Should().BeEquivalentTo(new InitialRunFailure(kind, tests, 42), options => options.WithStrictOrdering());

    [Fact]
    public void AFailureInColour_IsReadWithoutIt()
        => StrykerLog.FailureOfInitialRun("\u001b[91mOne or more tests failed in the initial\u001b[39m test run:\n\t\u001b[1ma page\u001b[22m shows\n\t\tno title\n", 42)
            !.Tests.Should().Equal("a page shows");

    [Fact]
    public void OnlyWhatFollowsTheFailuresLine_NamesAFailedTest()
        => StrykerLog.FailureOfInitialRun("\tan earlier line\n\t\tits detail\nOne or more tests failed in the initial test run:\n\ta page shows\n\t\tno title\n", 42)
            !.Tests.Should().Equal("a page shows");

    [Fact]
    public void ARunWhoseInitialRunPassed_HasNoFailure()
        => StrykerLog.FailureOfInitialRun("Initial test run succeeded. Ran 2 tests\n", 42).Should().BeNull();

    [Fact]
    public void ARunThatLoggedNoCount_HasNone()
        => StrykerLog.ReTests("Found 412 mutants\nDone in 3 minutes.\n").Should().BeNull();
}
