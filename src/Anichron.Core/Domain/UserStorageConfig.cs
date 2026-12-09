namespace Anichron.Core.Domain;

public class UserStorageConfig
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    // Stryker disable once String
    public string RootPath { get; set; } = string.Empty;
    public bool IsDisabled { get; set; }
    public bool IsRemoving { get; set; }

    // Navigation Properties
    public virtual User User { get; set; } = null!;
    public virtual ICollection<MediaAsset> Assets { get; set; } = [];
}
