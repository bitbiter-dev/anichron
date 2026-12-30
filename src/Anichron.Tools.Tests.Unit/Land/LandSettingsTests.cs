using Anichron.Tools.Land;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed class LandSettingsTests
{
    [Fact]
    public void Unset_TakesTheDefaults()
        => LandSettings.From(_ => null).Should().Be(new LandSettings(30, 7200, 300, 120, 600));

    [Fact]
    public void Empty_TakesTheDefaults()
        => LandSettings.From(_ => "").Should().Be(new LandSettings(30, 7200, 300, 120, 600));

    [Fact]
    public void Set_TakesTheValuesTheTimeoutInMinutes()
    {
        var values = new Dictionary<string, string>
        {
            ["LAND_POLL_SECONDS"] = "1",
            ["LAND_TIMEOUT_MINUTES"] = "2",
            ["LAND_MERGE_SECONDS"] = "3",
            ["LAND_CALL_SECONDS"] = "4",
            ["LAND_GIT_SECONDS"] = "5",
        };

        LandSettings.From(values.GetValueOrDefault).Should().Be(new LandSettings(1, 120, 3, 4, 5));
    }

    [Theory]
    [InlineData("ten")]
    [InlineData("-1")]
    [InlineData(" 5")]
    [InlineData("1.5")]
    public void AValueThatIsNoWholeNumber_IsAUsageError(string value)
    {
        var act = () => LandSettings.From(name => name == "LAND_MERGE_SECONDS" ? value : null);

        act.Should().Throw<ToolStopException>()
            .Which.Should().Match<ToolStopException>(stop =>
                stop.Message == $"LAND_MERGE_SECONDS must be a whole number, not '{value}'" && stop.ExitCode == 2);
    }
}
