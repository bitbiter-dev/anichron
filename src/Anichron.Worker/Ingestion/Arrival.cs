using Anichron.Core.Domain;
using NodaTime;

namespace Anichron.Worker.Ingestion;

/// <summary>The one place a row is stamped as arrived in its state (<c>GLOSSARY.md</c>, "Arrival").</summary>
/// <param name="clock">Says when.</param>
internal sealed class Arrival(IClock clock)
{
    /// <summary>The stamp a save puts on the rows that arrive in it.</summary>
    public ArrivalStamp Now() => new(clock.GetCurrentInstant());

    /// <summary>Stamps the rows as arrived at one instant.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="at">When they arrived.</param>
    public static void Stamp(IEnumerable<MediaAsset> rows, ArrivalStamp at)
    {
        foreach (var row in rows)
            row.ArrivedAt = at.At;
    }
}
