using Anichron.Tools.Land;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed class PullRequestShapeTests
{
    private const string body = "Closes #7.\n\n## Summary\n\nWhat.\n\n## Done\n\n| Row | Verdict | Claim | Evidence |\n";

    private const string limits = """
        export default [
          { name: 'Initial JS', path: loadedAtStart, limit: '250 kB', gzip: true },
          { name: 'CSS', path: 'dist/assets/*.css', limit: '15 kB', gzip: true },
        ];
        """;

    [Theory]
    [InlineData("feat(ui): A thing (#7)", body)]
    [InlineData("chore(core,worker,api): A thing (#7)", body)]
    [InlineData("feat!: A thing (#7)", body)]
    [InlineData("feat(ui): Two (#7, #964)", "Closes #964. Closes #7.\r\n\r\n## Summary\r\n\r\n## Done\r\n")]
    [InlineData("docs: No issue", "## Summary\n\nWhat.\n\n## Other\n\n## Done\n")]
    [InlineData("fix(x): A fenced heading is not one (#7)", "\nCloses #7.\n\n## Summary\n\n```\n## Done\n```\n\n## Done\n")]
    public void AShapedPr_Passes(string title, string text) => PullRequestShape.Refusal(title, text).Should().BeNull();

    [Theory]
    [InlineData("A thing (#7)", "the title 'A thing (#7)' is not 'type(scope): … (#N)'")]
    [InlineData("Feat(ui): A thing (#7)", "the title 'Feat(ui): A thing (#7)' is not 'type(scope): … (#N)'")]
    [InlineData("feat(ui):A thing (#7)", "the title 'feat(ui):A thing (#7)' is not 'type(scope): … (#N)'")]
    [InlineData("feat(UI): A thing (#7)", "the title 'feat(UI): A thing (#7)' is not 'type(scope): … (#N)'")]
    [InlineData("feat(ui): A thing (#8)", "the body starts 'Closes #7.', not 'Closes #8.'")]
    [InlineData("feat(ui): A thing (#7, #8)", "the body starts 'Closes #7.', not 'Closes #7. Closes #8.'")]
    [InlineData("feat(ui): A thing", "a body that closes an issue needs its number in the title: '… (#N)'")]
    [InlineData("feat(ui): A thing (7)", "a body that closes an issue needs its number in the title: '… (#N)'")]
    public void ATitleThatBreaksTheShape_IsRefused(string title, string refusal)
        => PullRequestShape.Refusal(title, body).Should().Be(refusal);

    [Theory]
    [InlineData("## Summary\n\n## Done\n", "the body starts '## Summary', not 'Closes #7.'")]
    [InlineData("Fixes #7.\n\n## Summary\n\n## Done\n", "the body starts 'Fixes #7.', not 'Closes #7.'")]
    [InlineData("Closes #7\n\n## Summary\n\n## Done\n", "the body starts 'Closes #7', not 'Closes #7.'")]
    [InlineData("Closes #7. And more.\n\n## Summary\n\n## Done\n", "the body starts 'Closes #7. And more.', not 'Closes #7.'")]
    [InlineData("", "the body starts '', not 'Closes #7.'")]
    [InlineData("Closes #7.\n\n## Done\n\n## Summary\n", "the body's first section is not ## Summary, or ## Done does not follow it")]
    [InlineData("Closes #7.\n\n## Summary\n", "the body's first section is not ## Summary, or ## Done does not follow it")]
    [InlineData("Closes #7.\n\n## Summary\n\n```\n## Done\n```\n", "the body's first section is not ## Summary, or ## Done does not follow it")]
    [InlineData("Closes #7.\n\nText.\n", "the body's first section is not ## Summary, or ## Done does not follow it")]
    public void ABodyThatBreaksTheShape_IsRefused(string text, string refusal)
        => PullRequestShape.Refusal("feat(ui): A thing (#7)", text).Should().Be(refusal);

    [Fact]
    public void ABodyThatClosesAnIssue_NeedsItInTheTitle()
        => PullRequestShape.Refusal("docs: No issue", body).Should().Be("a body that closes an issue needs its number in the title: '… (#N)'");

    [Theory]
    [InlineData("'250 kB'", "'250 kB'")]
    [InlineData("'250 kB'", "'249.5 kB'")]
    [InlineData("'250 kB'", "'250000 B'")]
    public void ALimitNotRaised_NeedsNoReason(string before, string after)
        => PullRequestShape.BundleRefusal(limits, limits.Replace(before, after, StringComparison.Ordinal), body).Should().BeNull();

    [Theory]
    [InlineData("'250 kB'", "'250.5 kB'")]
    [InlineData("'250 kB'", "'250001 B'")]
    public void ARaisedLimit_NeedsAReasonLine(string before, string after)
    {
        var raised = limits.Replace(before, after, StringComparison.Ordinal);

        PullRequestShape.BundleRefusal(limits, raised, body)
            .Should().Be("it raises the bundle limit Initial JS with no 'Bundle limit raised: <why>' line in its body");
        PullRequestShape.BundleRefusal(limits, raised, $"{body}\r\nBundle limit raised: the new player.\r\n").Should().BeNull();
        PullRequestShape.BundleRefusal(limits, raised, $"{body}\nBundle limit raised: \n").Should().NotBeNull();
        PullRequestShape.BundleRefusal(limits, raised, $"{body}\n Bundle limit raised: why\n").Should().NotBeNull();
    }

    [Fact]
    public void EveryRaisedLimit_IsNamed()
        => PullRequestShape.BundleRefusal(limits, limits.Replace("250 kB", "260 kB", StringComparison.Ordinal).Replace("15 kB", "16 kB", StringComparison.Ordinal), body)
            .Should().Be("it raises the bundle limit Initial JS, CSS with no 'Bundle limit raised: <why>' line in its body");

    [Fact]
    public void ANewLimit_IsNotARaise()
        => PullRequestShape.BundleRefusal(limits, limits.Replace("'CSS'", "'Styles'", StringComparison.Ordinal).Replace("15 kB", "99 kB", StringComparison.Ordinal), body)
            .Should().BeNull();

    [Theory]
    [InlineData(null, limits)]
    [InlineData(limits, null)]
    public void AMissingLimitsFile_NeedsNoReason(string? before, string? after)
        => PullRequestShape.BundleRefusal(before, after, body).Should().BeNull();
}
