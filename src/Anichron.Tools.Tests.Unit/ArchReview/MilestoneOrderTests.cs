using Anichron.Tools.ArchReview;

namespace Anichron.Tools.Tests.Unit.ArchReview;

public sealed class MilestoneOrderTests
{
    private const string Description = """
        How work gets reviewed. Beta comes later.

        Order:

        Alpha, the beta gate
        - #12 the review; then #30 its rerun
        - #38 the last

        Beta
        - #40 later
        """;

    private static OrderEntry[] Two => [new(7, "a rule for the Worker"), new(8, "low findings")];

    [Fact]
    public void Entries_GoFirstUnderTheirRelease_InTheGivenSequence()
        => MilestoneOrder.WithNext(Description, "alpha", Two).Should().Be("""
            How work gets reviewed. Beta comes later.

            Order:

            Alpha, the beta gate
            - #7 a rule for the Worker
            - #8 low findings
            - #12 the review; then #30 its rerun
            - #38 the last

            Beta
            - #40 later
            """);

    [Fact]
    public void AnEntryAlreadyThere_StaysWhereItIs()
        => MilestoneOrder.WithNext(Description, "beta", [new(38, "again"), new(30, "only named in another's entry"), new(3, "part of a number")])
            .Should().Be(Description.Replace("Beta\n", "Beta\n- #30 only named in another's entry\n- #3 part of a number\n", StringComparison.Ordinal));

    [Fact]
    public void WithEveryEntryThere_NothingChanges()
        => MilestoneOrder.WithNext(Description + "\r\n", "v1.0", [new(38, "again")]).Should().Be(Description + "\r\n");

    [Theory]
    [InlineData("v1.0", "Order:\n\nBeta\n- #4 x\n\nv1.1\n- #5 y", "Order:\n\nBeta\n- #4 x\n\nv1.0\n- #7 new\n\nv1.1\n- #5 y")]
    [InlineData("alpha", "Order:\n\nBeta\n- #4 x\n", "Order:\n\nAlpha\n- #7 new\n\nBeta\n- #4 x\n")]
    [InlineData("beta", "Order:\n\nAlpha\n- #4 x\n\n", "Order:\n\nAlpha\n- #4 x\n\nBeta\n- #7 new")]
    [InlineData("alpha", "Intro.\r\n\r\nOrder:\r\n", "Intro.\n\nOrder:\n\nAlpha\n- #7 new")]
    [InlineData("alpha", "Order:\n\nALPHA\n\n\n", "Order:\n\nALPHA\n- #7 new\n\n\n")]
    public void AReleaseTheOrderLacks_GetsItsHeadingAtItsPlace(string release, string before, string after)
        => MilestoneOrder.WithNext(before, release, [new(7, "new")]).Should().Be(after);

    [Fact]
    public void TextBeforeTheOrder_IsNeverPartOfIt()
        => MilestoneOrder.WithNext("Alpha\n- #7 in the intro\nv1.0\nOrder:\n", "alpha", [new(7, "new")])
            .Should().Be("Alpha\n- #7 in the intro\nv1.0\nOrder:\n\nAlpha\n- #7 new");

    [Theory]
    [InlineData("")]
    [InlineData("Order: none\n\nAlpha\n- #1 x")]
    public void ADescriptionWithoutAnOrder_IsNone(string description)
        => MilestoneOrder.WithNext(description, "alpha", Two).Should().BeNull();
}
