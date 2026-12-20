using Anichron.Infrastructure.Data;
using Anichron.Testing.Files;
using System.Text.RegularExpressions;

namespace Anichron.Infrastructure.Tests.Unit.Data;

public sealed partial class UnknownMigrationsExceptionTests
{
    [GeneratedRegex(@"\((docs/[^,]+), ""([^""]+)""\)\.$")]
    private static partial Regex Citation();

    [Fact]
    public void ThrowIfAny_AppliedIdsTheImageDoesNotKnow_RefusesNamingThemAndTheWayBack()
    {
        var refuse = () => UnknownMigrationsException.ThrowIfAny(
            applied: ["20260101000000_Baseline", "20250101000000_Old", "29991231000000_New"],
            known: ["20260101000000_Baseline"]);

        refuse.Should().Throw<UnknownMigrationsException>().WithMessage(
            "The database holds migrations this version of Anichron does not know: "
            + "20250101000000_Old, 29991231000000_New. Another version of Anichron made it: "
            + "run that version again, or restore the dump taken before the upgrade "
            + "(docs/self-hosting.md, \"Roll back\").");
    }

    [Fact]
    public void Message_CitesAHeadingOfTheDocItNames()
    {
        var message = new UnknownMigrationsException(["29991231000000_New"]).Message;

        var citation = Citation().Match(message);

        citation.Success.Should().BeTrue(message);
        File.ReadAllLines(RepositoryFile.Find(citation.Groups[1].Value))
            .Should().Contain($"## {citation.Groups[2].Value}");
    }

    [Theory]
    [InlineData]
    [InlineData("20260101000000_Baseline")]
    public void ThrowIfAny_EveryAppliedIdKnown_Passes(params string[] applied)
    {
        var check = () => UnknownMigrationsException.ThrowIfAny(
            applied, known: ["20260101000000_Baseline", "20260202000000_Next"]);

        check.Should().NotThrow();
    }
}
