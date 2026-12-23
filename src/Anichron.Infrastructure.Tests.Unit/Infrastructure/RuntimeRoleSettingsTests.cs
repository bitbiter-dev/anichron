using Anichron.Infrastructure.Configuration;
using Anichron.Infrastructure.Data;
using Anichron.Testing.Files;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.IO.Abstractions.TestingHelpers;
using System.Text.RegularExpressions;

namespace Anichron.Infrastructure.Tests.Unit.Infrastructure;

public sealed partial class RuntimeRoleSettingsTests
{
    private const string Missing =
        "anichron-migrate makes the role the API and Worker connect as, and these settings for it are not set: ";

    [GeneratedRegex(@"\((docs/[^,]+), ""([^""]+)""\)\.$")]
    private static partial Regex Citation();

    private static IConfiguration BuildConfig(Dictionary<string, string?> entries)
        => new ConfigurationBuilder().AddInMemoryCollection(entries).Build();

    private static Dictionary<string, string?> RuntimeConfig() => new()
    {
        ["POSTGRES_CONNECTION:USER"] = "owner",
        ["POSTGRES_RUNTIME:USER"] = "anichron_app",
        ["POSTGRES_RUNTIME:PASSWORD"] = "runtime-secret",
    };

    private static RuntimeRoleSettings Bind(Dictionary<string, string?> entries, MockFileSystem? fileSystem = null)
    {
        var settings = new RuntimeRoleSettings();
        DatabaseConfiguration.BindRuntimeRole(BuildConfig(entries), fileSystem ?? new MockFileSystem(), settings);
        return settings;
    }

    // ==========================================================================
    // AddRuntimeRoleSettings
    // ==========================================================================

    [Fact]
    public void AddRuntimeRoleSettings_BindsTheRuntimeSection()
    {
        using var provider = new ServiceCollection().AddRuntimeRoleSettings(BuildConfig(RuntimeConfig())).BuildServiceProvider();

        provider.GetRequiredService<IOptions<RuntimeRoleSettings>>().Value.Should().BeEquivalentTo(new
        {
            Username = "anichron_app",
            Password = "runtime-secret",
        });
    }

    // ==========================================================================
    // BindRuntimeRole
    // ==========================================================================

    [Fact]
    public void BindRuntimeRole_PasswordFileExists_WinsOverTheConfigKey()
    {
        const string filePath = "/run/secrets/db_runtime_pw";
        var fs = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            { filePath, new MockFileData("from-file\n") },
        });
        var entries = RuntimeConfig();
        entries["POSTGRES_RUNTIME:PASSWORD_FILE"] = filePath;

        Bind(entries, fs).Password.Should().Be("from-file");
    }

    [Fact]
    public void BindRuntimeRole_UserFileExists_ReadsTheUserFromIt()
    {
        const string filePath = "/run/secrets/db_runtime_user";
        var fs = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            { filePath, new MockFileData("file_app") },
        });
        var entries = RuntimeConfig();
        entries.Remove("POSTGRES_RUNTIME:USER");
        entries["POSTGRES_RUNTIME:USER_FILE"] = filePath;

        Bind(entries, fs).Username.Should().Be("file_app");
    }

    [Fact]
    public void BindRuntimeRole_ReadsNothingFromTheConnectionSection()
    {
        var settings = Bind(new Dictionary<string, string?>
        {
            ["POSTGRES_CONNECTION:USER"] = "owner",
            ["POSTGRES_CONNECTION:PASSWORD"] = "owner-secret",
        });

        settings.Username.Should().BeNull();
        settings.Password.Should().BeNull();
    }

    // ==========================================================================
    // ThrowIfUnusable
    // ==========================================================================

    [Fact]
    public void ThrowIfUnusable_BothSet_PassesForAnotherConnectionUser()
        => new RuntimeRoleSettings { Username = "anichron_app", Password = "p" }
            .Invoking(s => s.ThrowIfUnusable("owner")).Should().NotThrow();

    [Fact]
    public void ThrowIfUnusable_NothingSet_RefusesNamingEverySetting()
        => new RuntimeRoleSettings()
            .Invoking(s => s.ThrowIfUnusable("owner")).Should().Throw<RuntimeRoleSettingsException>()
            .WithMessage(Missing + "POSTGRES_RUNTIME__USER; POSTGRES_RUNTIME__PASSWORD (or POSTGRES_RUNTIME__PASSWORD_FILE) "
                + "(docs/self-hosting.md, \"Upgrade\").");

    [Fact]
    public void ThrowIfUnusable_PasswordMissing_RefusesNamingOnlyThePassword()
        => new RuntimeRoleSettings { Username = "anichron_app" }
            .Invoking(s => s.ThrowIfUnusable("owner")).Should().Throw<RuntimeRoleSettingsException>()
            .WithMessage(Missing + "POSTGRES_RUNTIME__PASSWORD (or POSTGRES_RUNTIME__PASSWORD_FILE) (docs/self-hosting.md, \"Upgrade\").");

    [Fact]
    public void ThrowIfUnusable_UserMissing_RefusesNamingOnlyTheUser()
        => new RuntimeRoleSettings { Password = "p" }
            .Invoking(s => s.ThrowIfUnusable("owner")).Should().Throw<RuntimeRoleSettingsException>()
            .WithMessage(Missing + "POSTGRES_RUNTIME__USER (docs/self-hosting.md, \"Upgrade\").");

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void ThrowIfUnusable_BlankValues_CountAsMissing(string blank)
        => new RuntimeRoleSettings { Username = blank, Password = blank }
            .Invoking(s => s.ThrowIfUnusable("owner")).Should().Throw<RuntimeRoleSettingsException>()
            .WithMessage(Missing + "POSTGRES_RUNTIME__USER; POSTGRES_RUNTIME__PASSWORD (or POSTGRES_RUNTIME__PASSWORD_FILE) *");

    [Fact]
    public void ThrowIfUnusable_TheConnectionsOwnUser_Refuses()
        => new RuntimeRoleSettings { Username = "anichron_admin", Password = "p" }
            .Invoking(s => s.ThrowIfUnusable("anichron_admin")).Should().Throw<RuntimeRoleSettingsException>()
            .WithMessage("POSTGRES_RUNTIME__USER is anichron_admin, the user anichron-migrate connects as. "
                + "The API and Worker need a role of their own (docs/self-hosting.md, \"Upgrade\").");

    [Fact]
    public void ThrowIfUnusable_AUserDifferingOnlyInCase_IsAnotherRole()
        => new RuntimeRoleSettings { Username = "Anichron_Admin", Password = "p" }
            .Invoking(s => s.ThrowIfUnusable("anichron_admin")).Should().NotThrow();

    // ==========================================================================
    // ThrowIfPrivileged
    // ==========================================================================

    [Fact]
    public void ThrowIfPrivileged_AnOrdinaryRole_Passes()
        => new RuntimeRoleSettings { Username = "anichron_app" }
            .Invoking(s => s.ThrowIfPrivileged(superuser: false, ownsObjects: false)).Should().NotThrow();

    [Theory]
    [InlineData(true, false, "is a superuser")]
    [InlineData(true, true, "is a superuser")]
    [InlineData(false, true, "owns database objects")]
    public void ThrowIfPrivileged_ASuperuserOrAnOwner_RefusesSayingWhich(bool superuser, bool ownsObjects, string reason)
        => new RuntimeRoleSettings { Username = "postgres" }
            .Invoking(s => s.ThrowIfPrivileged(superuser, ownsObjects)).Should().Throw<RuntimeRoleSettingsException>()
            .WithMessage($"POSTGRES_RUNTIME__USER is postgres, an existing role that {reason}. "
                + "anichron-migrate would take its rights and change its password. "
                + "The API and Worker need a role of their own (docs/self-hosting.md, \"Upgrade\").");

    [Fact]
    public void RuntimeRoleSettingsException_IsPermanent()
        => new RuntimeRoleSettings()
            .Invoking(s => s.ThrowIfUnusable("owner")).Should().Throw<PermanentStartupException>();

    [Theory]
    [InlineData(null)]
    [InlineData("anichron_admin")]
    public void Refusals_CiteAHeadingOfTheDocTheyName(string? username)
    {
        var refusal = new RuntimeRoleSettings { Username = username, Password = "p" }
            .Invoking(s => s.ThrowIfUnusable("anichron_admin")).Should().Throw<RuntimeRoleSettingsException>().Which.Message;

        var citation = Citation().Match(refusal);

        citation.Success.Should().BeTrue(refusal);
        File.ReadAllLines(RepositoryFile.Find(citation.Groups[1].Value))
            .Should().Contain($"## {citation.Groups[2].Value}");
    }
}
