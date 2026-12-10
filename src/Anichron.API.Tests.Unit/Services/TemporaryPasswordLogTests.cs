using Anichron.API.Services;
using Anichron.Testing.Files;
using Microsoft.Extensions.Logging.Testing;
using System.Text.RegularExpressions;

namespace Anichron.API.Tests.Unit.Services;

public sealed partial class TemporaryPasswordLogTests
{
    [Fact]
    public void Issued_LogsALineMigratePassphraseReadsThePassphraseFrom()
    {
        var logger = new FakeLogger<TemporaryPasswordLogTests>();

        TemporaryPasswordLog.Issued(logger, "mira", "meteor-dragon-slash");

        var match = MigratePassphrasePattern().Match(logger.LatestRecord.Message);
        Assert.Multiple(() =>
        {
            match.Success.Should().BeTrue();
            match.Groups[1].Value.Should().Be("meteor-dragon-slash");
        });
    }

    private static Regex MigratePassphrasePattern()
    {
        var script = File.ReadAllText(RepositoryFile.Find("scripts/migrate-passphrase.sh"));
        var sed = SedSubstitution().Match(script).Groups["pattern"].Value;
        sed.Should().NotBeEmpty("scripts/migrate-passphrase.sh reads the passphrase with one sed substitution");
        return new Regex(sed.Replace(@"\(", "(", StringComparison.Ordinal).Replace(@"\)", ")", StringComparison.Ordinal));
    }

    [GeneratedRegex(@"sed -n ""s/(?<pattern>.+)/\\1/p""")]
    private static partial Regex SedSubstitution();
}
