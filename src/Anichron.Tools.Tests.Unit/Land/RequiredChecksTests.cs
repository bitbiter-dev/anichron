using Anichron.Tools.Land;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed class RequiredChecksTests
{
    private static readonly string Head = Shas.Head0;

    private static PullRequestView View => new("OPEN", false, Head, "CLEAN");

    private static RequiredCheck[] Green => [new("CI gate", "pass"), new("CodeQL", "skipping")];

    [Fact]
    public void ReadyAndEveryRequiredCheckPassedOrSkipped_Passes()
        => RequiredChecks.Passed(View, Green, Head).Should().BeTrue();

    [Fact]
    public void NoView_HasNotPassed() => RequiredChecks.Passed(null, Green, Head).Should().BeFalse();

    [Fact]
    public void NoChecks_HaveNotPassed() => RequiredChecks.Passed(View, null, Head).Should().BeFalse();

    private static Dictionary<string, (PullRequestView View, RequiredCheck[] Checks)> NotPassed => new()
    {
        { "another head", (View with { HeadRefOid = Shas.Of(2) }, Green) },
        { "a draft", (View with { IsDraft = true }, Green) },
        { "behind", (View with { MergeStateStatus = "BEHIND" }, Green) },
        { "none reported", (View, []) },
        { "one pending", (View, [.. Green, new("Slow", "pending")]) },
        { "one failed", (View, [.. Green, new("Broken", "fail")]) },
        { "one cancelled", (View, [.. Green, new("Stopped", "cancel")]) },
    };

    public static TheoryData<string> NotPassedHeads => [.. NotPassed.Keys];

    [Theory]
    [MemberData(nameof(NotPassedHeads))]
    public void AHeadThatHasNotPassed_DoesNotPass(string head)
        => RequiredChecks.Passed(NotPassed[head].View, NotPassed[head].Checks, Head).Should().BeFalse();

    [Fact]
    public void ARequiredCheckNotReportedYet_IsPending()
        => RequiredChecks.Of(["CodeQL", "CI gate"], [new("CodeQL", "pass")])
            .Should().Equal(new RequiredCheck("CodeQL", "pass"), new RequiredCheck("CI gate", "pending"));

    [Fact]
    public void Failing_NamesEachFailedOrCancelledCheckWithItsBucket()
        => RequiredChecks.Failing([new("CI gate", "pass"), new("CodeQL", "fail"), new("Other", "cancel"), new("Slow", "pending")])
            .Should().Equal("CodeQL: fail", "Other: cancel");

    [Fact]
    public void Settled_NeedsAReportWithNothingPending()
    {
        RequiredChecks.Settled([]).Should().BeFalse();
        RequiredChecks.Settled([new("CI gate", "pending")]).Should().BeFalse();
        RequiredChecks.Settled([new("CI gate", "fail")]).Should().BeTrue();
    }
}
