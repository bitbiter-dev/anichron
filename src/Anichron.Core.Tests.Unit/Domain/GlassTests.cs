using Anichron.Core.Domain;

namespace Anichron.Core.Tests.Unit.Domain;

public sealed class GlassTests
{
    [Theory]
    [InlineData(0, "0.20")]
    [InlineData(24, "0.95")]
    [InlineData(10, "0.3")]
    [InlineData(1, "0.35")]
    [InlineData(23, "0.90")]
    public void Accepts_InRangeOnItsStep_IsTrue(int blur, string opacity)
        => Glass.Accepts(blur, decimal.Parse(opacity, System.Globalization.CultureInfo.InvariantCulture)).Should().BeTrue();

    [Theory]
    [InlineData(-1, "0.3")]
    [InlineData(25, "0.3")]
    [InlineData(10, "0.15")]
    [InlineData(10, "1.00")]
    [InlineData(10, "0.33")]
    [InlineData(10, "0.301")]
    public void Accepts_OutOfRangeOrOffItsStep_IsFalse(int blur, string opacity)
        => Glass.Accepts(blur, decimal.Parse(opacity, System.Globalization.CultureInfo.InvariantCulture)).Should().BeFalse();

    [Fact]
    public void Limits_AreBlur0To24By1AndOpacity20To95PercentBy5()
        => new[] { Glass.MinBlur, Glass.MaxBlur, Glass.BlurStep }.Should().Equal(0, 24, 1);

    [Fact]
    public void OpacityLimits_Are20To95PercentBy5()
        => new[] { Glass.MinOpacity, Glass.MaxOpacity, Glass.OpacityStep }.Should().Equal(0.2m, 0.95m, 0.05m);
}
