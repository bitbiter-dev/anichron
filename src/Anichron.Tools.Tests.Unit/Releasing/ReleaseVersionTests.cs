using Anichron.Tools.Releasing;

namespace Anichron.Tools.Tests.Unit.Releasing;

public sealed class ReleaseVersionTests
{
    [Theory]
    [InlineData("v1.0.0-alpha.1", "v1.0.0-alpha.2 v1.0.0-beta.1")]
    [InlineData("v1.0.0-alpha.9 v1.0.0-alpha.10", "v1.0.0-alpha.11 v1.0.0-beta.1")]
    [InlineData("v1.0.0-beta.1 v1.0.0-alpha.3", "v1.0.0-beta.2 v1.0.0")]
    [InlineData("v1.0.0 v1.0.0-beta.4", "v2.0.0 v1.1.0 v1.0.1")]
    [InlineData("v1.9.3 v1.10.2 v1.10.1 v0.20.0", "v2.0.0 v1.11.0 v1.10.3")]
    [InlineData("v1.0.0-alpha.1 v1.1 v9.0.0-rc1 nightly v2.0.0-alpha.0 xv3.0.0 v3.0.0x v03.0.0 v9999999999.0.0", "v1.0.0-alpha.2 v1.0.0-beta.1")]
    [InlineData("", "v1.0.0-alpha.1 v1.0.0-beta.1")]
    public void Next_FollowsTheNewestTag(string tags, string next)
        => ReleaseVersion.Next(tags.Split(' ')).Select(option => option.Version.Tag).Should().Equal(next.Split(' '));

    [Fact]
    public void Next_SaysWhatEachVersionMeans()
    {
        Meanings("v1.0.0-alpha.1").Should().Equal("another dry run of the release path, not for use", "the first beta");
        Meanings("v1.0.0-beta.1").Should().Equal("another beta", "the stable release");
        Meanings("v1.0.0").Should().Equal(
            "major: an upgrade needs manual action, a configuration change or a break in ADR 0022's data promise",
            "minor: new features",
            "patch: fixes only");
    }

    private static IEnumerable<string> Meanings(string tag) => ReleaseVersion.Next([tag]).Select(option => option.Meaning);

    [Fact]
    public void Next_AfterAnUnknownLabel_Stops()
        => FluentActions.Invoking(() => ReleaseVersion.Next(["v1.0.0-rc.1", "v1.0.0-beta.2"]))
            .Should().Throw<ToolStopException>().WithMessage("the newest release tag, v1.0.0-rc.1, is no alpha, beta or stable release");

    [Theory]
    [InlineData("v1.0.0-alpha.2", null, false)]
    [InlineData("v1.0.0-beta.1", "alpha", false)]
    [InlineData("v1.0.0-beta.2", null, false)]
    [InlineData("v1.0.0", "beta", true)]
    [InlineData("v1.1.0", null, false)]
    public void TheGate_IsTheLabelOfThePhaseThatEnds(string tag, string? label, bool firstStable)
    {
        var version = ReleaseVersion.Parse(tag)!;

        version.GateLabel.Should().Be(label);
        version.IsFirstStable.Should().Be(firstStable);
    }
}
