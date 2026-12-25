using Anichron.API.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Anichron.API.Tests.Unit.Infrastructure;

internal static class ApiWebHost
{
    /// <summary>The API's own host, <c>Program.cs</c> and all, whose database is unreachable.</summary>
    /// <param name="configure">Changes the host further.</param>
    public static WebApplicationFactory<AuthService> WithUnreachableDatabase(Action<IWebHostBuilder>? configure = null)
        => new WebApplicationFactory<AuthService>().WithWebHostBuilder(web =>
        {
            web.UseSetting("Jwt:Secret", "api-web-host-test-secret-at-least-32-bytes")
                .UseSetting("POSTGRES_CONNECTION:HOST", "unreachable.invalid")
                .UseSetting("POSTGRES_CONNECTION:DBNAME", "anichron")
                .UseSetting("POSTGRES_CONNECTION:USER", "anichron")
                .UseSetting("POSTGRES_CONNECTION:PASSWORD", "anichron");
            configure?.Invoke(web);
        });
}
