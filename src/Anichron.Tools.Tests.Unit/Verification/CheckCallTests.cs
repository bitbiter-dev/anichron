using Anichron.Tools.Verification;

namespace Anichron.Tools.Tests.Unit.Verification;

/// <summary>What a named check runs, and what it waits for.</summary>
public sealed class CheckCallTests
{
    private static readonly string[] filter = ["--filter-method", "A.B.C"];

    private static Check Lint => new("lint", ["pnpm", "exec", "eslint"], Slot.Light, [["eslint"]])
    {
        Directory = "src/Ui",
        All = ["."],
        Fix = ["--fix"],
        Targets = Targets.Files,
    };

    private static Check Format => new("format", ["dotnet", "format", "src"], Slot.Light, [["dotnet", "format"]])
    {
        Judge = ["--verify-no-changes"],
        Fix = [],
        Files = ["--include"],
        Targets = Targets.Files,
    };

    private static Check Test => new("test", ["dotnet", "test"], Slot.Light, [["dotnet", "test"]])
    {
        All = ["--solution", "src"],
        Targets = Targets.Project,
        Selects = ["--filter-method"],
    };

    private static CheckCall Call(Check check, bool fix = false, string[]? targets = null, string[]? flags = null)
        => CheckCall.Of(check, fix, targets ?? [], flags ?? [], "/repo", "/repo/src");

    [Fact]
    public void ACheckWithoutATarget_JudgesEverythingInItsSlot()
        => Call(Format).Should().BeEquivalentTo(new CheckCall(["dotnet", "format", "src", "--verify-no-changes"], "/repo", Slot.Light));

    [Fact]
    public void AFix_TakesTheChecksSlot()
        => Call(Lint, fix: true).Should().BeEquivalentTo(new CheckCall(["pnpm", "exec", "eslint", "--fix", "."], "/repo/src/Ui", Slot.Light));

    [Fact]
    public void NamedFiles_AreReadFromTheCallersDirectoryAndTakeNoSlot()
        => Call(Lint, targets: ["Ui/a.ts"]).Should().BeEquivalentTo(new CheckCall(["pnpm", "exec", "eslint", "a.ts"], "/repo/src/Ui", Slot.None));

    [Fact]
    public void NamedFiles_FollowTheFlagThatTakesThem()
        => Call(Format, fix: true, targets: ["A.cs"]).Command.Should().Equal("dotnet", "format", "src", "--include", "src/A.cs");

    [Fact]
    public void AWholeProjectsTests_TakeTheSlot()
        => Call(Test, targets: ["Core.Tests.Unit"]).Should().BeEquivalentTo(
            new CheckCall(["dotnet", "test", "--project", "src/Core.Tests.Unit"], "/repo", Slot.Light));

    [Fact]
    public void TheIntegrationTests_AreRefusedAsUnitTests()
    {
        var call = () => Call(Test, flags: ["-p:TestSuite=Integration"]);

        call.Should().Throw<ToolStopException>()
            .WithMessage("test runs the unit tests; the integration tests are scripts/verify.sh integration").Which.ExitCode.Should().Be(2);
    }

    [Fact]
    public void AScript_IsTheOneOfTheCheckout()
        => Call(new Check("docs", ["scripts/docs-guard.sh", "all"], Slot.None, [])).Command.Should().Equal("/repo/scripts/docs-guard.sh", "all");

    [Fact]
    public void FilteredTests_TakeNoSlot()
        => Call(Test, targets: ["Core.Tests.Unit"], flags: filter).Should().BeEquivalentTo(
            new CheckCall(["dotnet", "test", "--project", "src/Core.Tests.Unit", .. filter], "/repo", Slot.None));

    [Theory]
    [InlineData("src/Core.Tests.Unit")]
    [InlineData("Core.Tests.Unit/")]
    [InlineData("../src/Core.Tests.Unit/Core.Tests.Unit.csproj")]
    public void ATestProject_CanBeNamedByItsPath(string target)
        => Call(Test, targets: [target]).Command.Should().Equal("dotnet", "test", "--project", "src/Core.Tests.Unit");

    [Fact]
    public void AFilterWithItsValueAttached_TakesNoSlot()
        => Call(Test, flags: ["--filter-method=A.B.C"]).Slot.Should().Be(Slot.None);

    [Fact]
    public void AFilterThatOnlyLeavesOut_KeepsTheSlot()
        => Call(Test, flags: ["--filter-not-class", "A"]).Slot.Should().Be(Slot.Light);

    [Fact]
    public void AFixOfACheckThatHasNone_IsRefused()
        => FluentActions.Invoking(() => Call(Test, fix: true)).Should().Throw<ToolStopException>()
            .Where(stop => stop.ExitCode == 2).WithMessage("test has no --fix");

    [Fact]
    public void ATargetOfACheckThatTakesNone_IsRefused()
        => FluentActions.Invoking(() => Call(new Check("depcruise", ["pnpm", "depcruise"], Slot.None, []), targets: ["a"]))
            .Should().Throw<ToolStopException>().Where(stop => stop.ExitCode == 2).WithMessage("depcruise takes no target");
}
