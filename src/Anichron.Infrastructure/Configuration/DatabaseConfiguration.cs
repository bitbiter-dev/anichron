using Anichron.Infrastructure.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.IO.Abstractions;

namespace Anichron.Infrastructure.Configuration;

public static class DatabaseConfiguration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddDatabaseSettings(IConfiguration configuration)
        {
            services.AddOptions<DatabaseConnectionSettings>()
                .Configure(settings => Bind(configuration, new FileSystem(), settings))
                .ValidateOnStart();
            return services.AddSingleton<IValidateOptions<DatabaseConnectionSettings>, DatabaseSettingsValidator>();
        }

        /// <summary>Binds <c>POSTGRES_RUNTIME</c>, never validated at start: <c>anichron-migrate</c> refuses it on its own path
        /// (<see cref="RuntimeRoleSettings.ThrowIfUnusable"/>).</summary>
        /// <param name="configuration">The host's configuration.</param>
        public IServiceCollection AddRuntimeRoleSettings(IConfiguration configuration)
        {
            services.AddOptions<RuntimeRoleSettings>()
                .Configure(settings => BindRuntimeRole(configuration, new FileSystem(), settings));
            return services;
        }
    }

    internal static void Bind(IConfiguration configuration, IFileSystem fileSystem, DatabaseConnectionSettings settings)
    {
        var section = configuration.GetSection("POSTGRES_CONNECTION");

        settings.Host = section["HOST"];
        settings.Database = section["DBNAME"];
        settings.Port = int.TryParse(section["PORT"], out var port) ? port : PostgresConstants.DefaultPort;
        settings.Username = SecretOrConfig(section, "USER_FILE", "USER", fileSystem);
        settings.Password = SecretOrConfig(section, "PASSWORD_FILE", "PASSWORD", fileSystem);
    }

    internal static void BindRuntimeRole(IConfiguration configuration, IFileSystem fileSystem, RuntimeRoleSettings settings)
    {
        var section = configuration.GetSection("POSTGRES_RUNTIME");

        settings.Username = SecretOrConfig(section, "USER_FILE", "USER", fileSystem);
        settings.Password = SecretOrConfig(section, "PASSWORD_FILE", "PASSWORD", fileSystem);
    }

    private static string? SecretOrConfig(
        IConfigurationSection section, string fileKey, string configKey, IFileSystem fileSystem)
    {
        var filePath = section[fileKey];
        return !string.IsNullOrEmpty(filePath) && fileSystem.File.Exists(filePath)
            ? fileSystem.File.ReadAllText(filePath).Trim()
            : section[configKey];
    }
}
