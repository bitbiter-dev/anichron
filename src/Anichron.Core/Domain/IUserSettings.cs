namespace Anichron.Core.Domain;

/// <summary>A user's settings: the only members of <see cref="User"/> a settings write may set.</summary>
public interface IUserSettings
{
    string? Language { get; set; }
    bool StoryOpeningEnabled { get; set; }
    bool StoryReactionsEnabled { get; set; }
    bool StoryYearChangeEnabled { get; set; }
    Glass? Glass { get; set; }
}
