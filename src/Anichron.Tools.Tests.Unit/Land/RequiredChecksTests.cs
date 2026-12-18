using Anichron.Tools.Land;
using static Anichron.Tools.Tests.Unit.Land.FakeGitHub;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed class RequiredChecksTests
{
    private static readonly string Head = Shas.Head0;

    private static PullRequestView View(params CheckRun[] checks) => new("OPEN", false, Head, "CLEAN", checks);

    private static CheckRun Gate(string conclusion, string completed = "2026-11-13T10:40:00Z")
        => Check("CI gate", "COMPLETED", conclusion, completed);

    private static CheckRun CodeQl(string conclusion, string completed = "2026-11-13T10:05:00Z")
        => Check("CodeQL", "COMPLETED", conclusion, completed);

    [Theory]
    [InlineData("NEUTRAL")]
    [InlineData("SUCCESS")]
    public void ASuccessfulGateAndAPassedCodeQl_Pass(string codeQl)
        => RequiredChecks.Passed(View(Gate("SUCCESS"), CodeQl(codeQl)), Head).Should().BeTrue();

    [Fact]
    public void NoView_HasNotPassed() => RequiredChecks.Passed(null, Head).Should().BeFalse();

    private static Dictionary<string, PullRequestView> NotPassed => new()
    {
        { "another head", View(Gate("SUCCESS"), CodeQl("SUCCESS")) with { HeadRefOid = Shas.Of(2) } },
        { "a draft", View(Gate("SUCCESS"), CodeQl("SUCCESS")) with { IsDraft = true } },
        { "behind", View(Gate("SUCCESS"), CodeQl("SUCCESS")) with { MergeStateStatus = "BEHIND" } },
        { "no gate", View(CodeQl("SUCCESS")) },
        { "no CodeQL", View(Gate("SUCCESS")) },
        { "a neutral gate", View(Gate("NEUTRAL"), CodeQl("SUCCESS")) },
        { "a skipped CodeQL", View(Gate("SUCCESS"), CodeQl("SKIPPED")) },
        { "a newer failed gate", View(Gate("SUCCESS"), CodeQl("SUCCESS"), Gate("FAILURE", "2026-11-13T11:00:00Z")) },
        { "a gate still running", View(Gate("SUCCESS"), CodeQl("SUCCESS"), Check("CI gate", "IN_PROGRESS", "", "")) },
        { "a CodeQL still running", View(Gate("SUCCESS"), CodeQl("SUCCESS"), Check("CodeQL", "QUEUED", "", "")) },
    };

    public static TheoryData<string> NotPassedHeads => [.. NotPassed.Keys];

    [Theory]
    [MemberData(nameof(NotPassedHeads))]
    public void AHeadThatHasNotPassed_DoesNotPass(string head)
        => RequiredChecks.Passed(NotPassed[head], Head).Should().BeFalse();

    [Fact]
    public void AnOlderFailedGate_IsOutrunByTheNewestOne()
        => RequiredChecks.Passed(
                View(Gate("FAILURE", "2026-11-13T09:00:00Z"), Gate("SUCCESS"), CodeQl("NEUTRAL"), Check(null!, null!, null!, "")),
                Head)
            .Should().BeTrue();
}
