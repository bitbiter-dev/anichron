namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>
/// A fraction as libheif computes with it: never reduced, halved when it outgrows its range, rounded by truncating
/// integer division. Its denominator is always positive.
/// </summary>
internal readonly record struct HeifFraction
{
    private const int maxParsed = 0x10000;

    private HeifFraction(long numerator, long denominator)
    {
        while (numerator is < int.MinValue or > int.MaxValue || denominator > int.MaxValue)
            (numerator, denominator) = ((numerator + Math.Sign(numerator)) / 2, (denominator + 1) / 2);

        Numerator = numerator;
        Denominator = denominator;
    }

    public long Numerator { get; }

    public long Denominator { get; }

    /// <summary>The fraction a box's fields give, or null when libheif rejects them.</summary>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator.</param>
    public static HeifFraction? Parse(long numerator, long denominator)
    {
        if (numerator is < int.MinValue or > int.MaxValue || denominator is <= 0 or > int.MaxValue)
            return null;
        while (denominator > maxParsed)
            (numerator, denominator) = (numerator / 2, denominator / 2);
        while (denominator > 1 && numerator is < -maxParsed or > maxParsed)
            (numerator, denominator) = (numerator / 2, denominator / 2);
        return new HeifFraction(numerator, denominator);
    }

    public HeifFraction Add(HeifFraction other)
        => Denominator == other.Denominator
            ? new(Numerator + other.Numerator, Denominator)
            : new((Numerator * other.Denominator) + (other.Numerator * Denominator), Denominator * other.Denominator);

    public HeifFraction Add(long value) => new(Numerator + (value * Denominator), Denominator);

    public HeifFraction Subtract(HeifFraction other)
        => Denominator == other.Denominator
            ? new(Numerator - other.Numerator, Denominator)
            : new((Numerator * other.Denominator) - (other.Numerator * Denominator), Denominator * other.Denominator);

    public HeifFraction Subtract(long value) => new(Numerator - (value * Denominator), Denominator);

    public HeifFraction Divide(long value) => new(Numerator, Denominator * value);

    public long RoundDown() => Numerator / Denominator;

    public long Round() => (Numerator + (Denominator / 2)) / Denominator;
}
