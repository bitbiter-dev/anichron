using Anichron.Infrastructure.Data;

namespace Anichron.Infrastructure.Tests.Unit.Data;

public sealed class ScramVerifierTests
{
    private static readonly byte[] Rfc7677Salt = Convert.FromBase64String("W22ZaJ0SNY7soEsUEjb6gQ==");

    [Fact]
    public void Of_TheExampleOfRfc7677_IsItsStoredAndServerKey()
        => ScramVerifier.Of("pencil", Rfc7677Salt, 4096).Should().Be(
            "SCRAM-SHA-256$4096:W22ZaJ0SNY7soEsUEjb6gQ==$WG5d8oPm3OtcPnkdi4Uo7BkeZkBFzpcXkuLmtbsT4qY=:wfPLwcE6nTWhTAmQ7tl2KeoiWGPlZqQxSrmfPwDl2dU=");

    [Fact]
    public void Of_ACompatibilityCharacter_IsTheVerifierOfItsPlainForm()
        => ScramVerifier.Of("\uFB01sh", Rfc7677Salt, 4096).Should().Be(ScramVerifier.Of("fish", Rfc7677Salt, 4096));

    [Fact]
    public void Of_APassword_TakesAHundredThousandIterations()
        => ScramVerifier.Of("pencil").Should().StartWith("SCRAM-SHA-256$100000:");

    [Fact]
    public void Of_TheSamePasswordTwice_TakesANewSaltOfSixteenBytes()
    {
        var salts = new[] { ScramVerifier.Of("pencil"), ScramVerifier.Of("pencil") }
            .Select(verifier => Convert.FromBase64String(verifier.Split('$')[1].Split(':')[1])).ToList();

        salts[0].Should().HaveCount(16);
        salts[1].Should().HaveCount(16).And.NotEqual(salts[0]);
    }
}
