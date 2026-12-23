namespace Anichron.Infrastructure.Configuration;

/// <summary>The role the API and Worker connect as, which <c>anichron-migrate</c> makes and grants to.</summary>
public sealed class RuntimeRoleSettings
{
    private const string citation = " (docs/self-hosting.md, \"Upgrade\").";

    public string? Username { get; set; }
    public string? Password { get; set; }

    /// <summary>Refuses settings the role cannot be made from: one missing, or the user migrate connects as.</summary>
    /// <param name="connectionUser">The user <c>anichron-migrate</c> connects as.</param>
    /// <exception cref="RuntimeRoleSettingsException">The settings cannot make the role.</exception>
    public void ThrowIfUnusable(string connectionUser)
    {
        List<string> missing = [];
        if (string.IsNullOrWhiteSpace(Username))
            missing.Add("POSTGRES_RUNTIME__USER");
        if (string.IsNullOrWhiteSpace(Password))
            missing.Add("POSTGRES_RUNTIME__PASSWORD (or POSTGRES_RUNTIME__PASSWORD_FILE)");
        if (missing.Count > 0)
        {
            throw new RuntimeRoleSettingsException(
                "anichron-migrate makes the role the API and Worker connect as, and these settings for it are not set: "
                + string.Join("; ", missing) + citation);
        }

        if (Username == connectionUser)
        {
            throw new RuntimeRoleSettingsException(
                $"POSTGRES_RUNTIME__USER is {Username}, the user anichron-migrate connects as. "
                + "The API and Worker need a role of their own" + citation);
        }
    }
}
