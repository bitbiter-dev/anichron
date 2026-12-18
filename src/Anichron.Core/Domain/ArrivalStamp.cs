namespace Anichron.Core.Domain;

/// <summary>The instant rows take as their <see cref="MediaAsset.ArrivedAt"/>, made only by the Worker's <c>Arrival</c>.</summary>
public sealed record ArrivalStamp
{
    /// <summary>Stamps an instant.</summary>
    /// <param name="at">When the rows arrive.</param>
    public ArrivalStamp(Instant at) => At = at;

    public Instant At { get; }
}
