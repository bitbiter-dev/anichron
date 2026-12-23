namespace Anichron.Core.Domain;

public class User : IUserSettings
{
    public const int LanguageMaxLength = 30;

    public Guid Id { get; set; }
    // Stryker disable once String
    public string Username { get; set; } = string.Empty;
    // Stryker disable once String
    public string Email { get; set; } = string.Empty;
    // Stryker disable once String
    public string PasswordHash { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
    public bool IsDisabled { get; set; }
    public bool MustChangePassword { get; set; }
    public required Guid SecurityStamp { get; init; }
    public bool StoryOpeningEnabled { get; set; } = true;
    public bool StoryReactionsEnabled { get; set; } = true;
    public bool StoryYearChangeEnabled { get; set; } = true;
    public string? Language { get; set; }
    public Glass? Glass { get; set; }

    // Navigation Properties
    public virtual ICollection<UserStorageConfig> StorageConfigs { get; set; } = [];
    public virtual ICollection<AssetInteraction> Interactions { get; set; } = [];
    public virtual ICollection<RefreshToken> RefreshTokens { get; set; } = [];
}
