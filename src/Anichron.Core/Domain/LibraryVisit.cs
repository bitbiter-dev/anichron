namespace Anichron.Core.Domain;

public class LibraryVisit
{
    public Guid UserId { get; set; }
    public LibraryList List { get; set; }
    public Instant VisitedAt { get; set; }
}
