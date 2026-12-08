using Anichron.Worker.Ingestion.Extraction;

namespace Anichron.Worker.Tests.Unit.Ingestion.Extraction;

public sealed class HeifFractionTests
{
    private static HeifFraction F(long numerator, long denominator) => HeifFraction.Parse(numerator, denominator)!.Value;

    private static (long, long) Parts(HeifFraction fraction) => (fraction.Numerator, fraction.Denominator);

    [Theory]
    [InlineData(3, 0)]
    [InlineData(3, -1)]
    [InlineData(3, 2_147_483_648)]
    [InlineData(2_147_483_648, 1)]
    [InlineData(-2_147_483_649, 1)]
    public void Parse_FieldsLibheifRejects_IsNull(long numerator, long denominator)
        => HeifFraction.Parse(numerator, denominator).Should().BeNull();

    [Theory]
    [InlineData(-5, 2, -5, 2)]
    [InlineData(4, 2, 4, 2)]
    [InlineData(1, 1, 1, 1)]
    [InlineData(2_147_483_647, 1, 2_147_483_647, 1)]
    [InlineData(-2_147_483_648, 1, -2_147_483_648, 1)]
    [InlineData(1, 65_536, 1, 65_536)]
    [InlineData(65_536, 2, 65_536, 2)]
    [InlineData(-65_536, 2, -65_536, 2)]
    public void Parse_FieldsInRange_AreKeptUnreduced(long numerator, long denominator, long expectedNumerator, long expectedDenominator)
        => Parts(F(numerator, denominator)).Should().Be((expectedNumerator, expectedDenominator));

    [Theory]
    [InlineData(1, 65_537, 0, 32_768)]
    [InlineData(100, 131_072, 50, 65_536)]
    [InlineData(-7, 262_145, -1, 65_536)]
    [InlineData(65_537, 2, 32_768, 1)]
    [InlineData(-65_537, 2, -32_768, 1)]
    [InlineData(300_000, 8, 37_500, 1)]
    [InlineData(3, 2_147_483_647, 0, 65_535)]
    public void Parse_FieldsPastLibheifsLimit_AreHalvedUntilWithinIt(
        long numerator, long denominator, long expectedNumerator, long expectedDenominator)
        => Parts(F(numerator, denominator)).Should().Be((expectedNumerator, expectedDenominator));

    [Fact]
    public void Add_SameDenominator_AddsTheNumerators()
        => Parts(F(1, 2).Add(F(1, 2))).Should().Be((2, 2));

    [Fact]
    public void Add_OtherDenominator_CrossMultiplies()
        => Parts(F(1, 2).Add(F(1, 3))).Should().Be((5, 6));

    [Fact]
    public void Subtract_SameDenominator_SubtractsTheNumerators()
        => Parts(F(3, 2).Subtract(F(1, 2))).Should().Be((2, 2));

    [Fact]
    public void Subtract_OtherDenominator_CrossMultiplies()
        => Parts(F(1, 2).Subtract(F(1, 3))).Should().Be((1, 6));

    [Fact]
    public void Add_Integer_AddsItInTheDenominator()
        => Parts(F(1, 2).Add(3)).Should().Be((7, 2));

    [Fact]
    public void Subtract_Integer_SubtractsItInTheDenominator()
        => Parts(F(1, 2).Subtract(3)).Should().Be((-5, 2));

    [Fact]
    public void Divide_Integer_MultipliesTheDenominator()
        => Parts(F(3, 2).Divide(2)).Should().Be((3, 4));

    [Fact]
    public void Divide_ToTheLargestInt32Denominator_KeepsIt()
        => Parts(F(1, 1).Divide(2_147_483_647)).Should().Be((1, 2_147_483_647));

    [Fact]
    public void Add_DenominatorPastInt32_HalvesBothRoundingAwayFromZero()
        => Parts(F(1, 65_536).Add(F(1, 65_535))).Should().Be((65_536, 2_147_450_880));

    [Fact]
    public void Add_NegativeAndDenominatorPastInt32_HalvesTheNumeratorAwayFromZero()
        => Parts(F(-1, 65_536).Add(F(-1, 65_535))).Should().Be((-65_536, 2_147_450_880));

    [Fact]
    public void Add_ZeroNumeratorAndDenominatorPastInt32_KeepsZero()
        => Parts(F(65_536, 65_536).Add(F(-65_535, 65_535))).Should().Be((0, 2_147_450_880));

    [Fact]
    public void Add_NumeratorPastInt32_HalvesItAndTheDenominator()
        => Parts(F(1, 1).Add(2_147_483_647)).Should().Be((1_073_741_824, 1));

    [Fact]
    public void Subtract_NumeratorBelowInt32_HalvesItAwayFromZero()
        => Parts(F(-2, 1).Subtract(2_147_483_647)).Should().Be((-1_073_741_825, 1));

    [Theory]
    [InlineData(7, 2, 3)]
    [InlineData(-7, 2, -3)]
    [InlineData(6, 2, 3)]
    [InlineData(2, 3, 0)]
    public void RoundDown_TruncatesTowardsZero(long numerator, long denominator, long expected)
        => F(numerator, denominator).RoundDown().Should().Be(expected);

    [Theory]
    [InlineData(7, 2, 4)]
    [InlineData(-7, 2, -3)]
    [InlineData(-10, 2, -4)]
    [InlineData(2, 3, 1)]
    [InlineData(1, 3, 0)]
    [InlineData(5, 4, 1)]
    public void Round_AddsHalfTheDenominatorAndTruncatesTowardsZero(long numerator, long denominator, long expected)
        => F(numerator, denominator).Round().Should().Be(expected);
}
