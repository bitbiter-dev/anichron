using Anichron.Infrastructure.Data;

namespace Anichron.Infrastructure.Tests.Unit.Data;

public sealed class UnknownMigrationsExceptionTests
{
    [Fact]
    public void ThrowIfAny_AppliedIdsTheImageDoesNotKnow_RefusesNamingThemAndTheResets()
    {
        var refuse = () => UnknownMigrationsException.ThrowIfAny(
            applied: ["20260101000000_Baseline", "20250101000000_Old", "29991231000000_New"],
            known: ["20260101000000_Baseline"]);

        refuse.Should().Throw<UnknownMigrationsException>().WithMessage(
            "The database holds migrations this version of Anichron does not know: "
            + "20250101000000_Old, 29991231000000_New. Another version of Anichron made it: "
            + "run that version, or start from an empty database "
            + "(docs/development.md, \"The local database\").");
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
