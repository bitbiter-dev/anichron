using Anichron.API.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Anichron.API.Tests.Unit.Infrastructure;

/// <summary>
/// The API's own host, <c>Program.cs</c> and all, whose database is unreachable. Its content root, where
/// <c>Program</c> writes <c>configuration/app.ini</c>, is a directory of its own, deleted with the host.
/// </summary>
/// <param name="configure">Changes the host further.</param>
internal sealed class ApiWebHost(Action<IWebHostBuilder>? configure = null) : WebApplicationFactory<AuthService>
{
    private readonly string contentRoot = Directory.CreateTempSubdirectory("anichron-api-host-").FullName;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContentRoot(contentRoot)
            .UseSetting("Jwt:Secret", "api-web-host-test-secret-at-least-32-bytes")
            .UseSetting("POSTGRES_CONNECTION:HOST", "unreachable.invalid")
            .UseSetting("POSTGRES_CONNECTION:DBNAME", "anichron")
            .UseSetting("POSTGRES_CONNECTION:USER", "anichron")
            .UseSetting("POSTGRES_CONNECTION:PASSWORD", "anichron");
        configure?.Invoke(builder);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(contentRoot))
            Directory.Delete(contentRoot, recursive: true);
    }
}
