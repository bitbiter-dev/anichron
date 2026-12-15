using Anichron.Core.Domain;
using NodaTime;

namespace Anichron.Worker.Ingestion;

/// <summary>The one place a row is stamped as arrived in its state: inserted, took new content, restored or soft-deleted.</summary>
/// <param name="clock">Says when.</param>
internal sealed class Arrival(IClock clock)
{
    /// <summary>The instant a bulk soft-delete stamps on the rows it soft-deletes.</summary>
    public Instant Now() => clock.GetCurrentInstant();

    /// <summary>Stamps the row as arrived now.</summary>
    /// <param name="asset">The row.</param>
    public void Stamp(MediaAsset asset) => asset.ArrivedAt = Now();
}
