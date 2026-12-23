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

    /// <summary>Refuses an existing role that another use of the database server has.</summary>
    /// <param name="superuser">Whether the role is a superuser.</param>
    /// <param name="ownsObjects">Whether the role owns a database or anything in one.</param>
    /// <exception cref="RuntimeRoleSettingsException">The role is a superuser or an owner.</exception>
    public void ThrowIfPrivileged(bool superuser, bool ownsObjects)
    {
        if (superuser || ownsObjects)
        {
            throw new RuntimeRoleSettingsException(
                $"POSTGRES_RUNTIME__USER is {Username}, an existing role that {(superuser ? "is a superuser" : "owns database objects")}. "
                + "anichron-migrate would take its rights and change its password. "
                + "The API and Worker need a role of their own" + citation);
        }
    }
}
