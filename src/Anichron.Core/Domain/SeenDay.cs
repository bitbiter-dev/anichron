namespace Anichron.Core.Domain;

public class SeenDay
{
    public Guid UserId { get; set; }
    public LocalDate Date { get; set; }
    public Instant SeenAt { get; set; }
}
