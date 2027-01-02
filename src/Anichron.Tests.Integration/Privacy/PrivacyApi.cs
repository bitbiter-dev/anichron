using Anichron.API.Security;
using Anichron.API.Tests.Unit.Infrastructure;
using Anichron.Infrastructure.Storage;
using Anichron.Testing.Time;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.ServerSentEvents;
using System.Text;

namespace Anichron.Tests.Integration.Privacy;

/// <summary>What a run of attempts must do to the owner's rows.</summary>
internal enum OwnersRows
{
    Untouched = 0,

    /// <summary>Every write that succeeds changes them.</summary>
    ChangedByEveryWrite = 1,
    NotCompared = 2,
}

/// <summary>The API's own host over seeded <see cref="PrivateLibraries"/>.</summary>
internal sealed class PrivacyApi : IAsyncDisposable
{
    private readonly string connectionString;
    private readonly ApiWebHost host;

    private PrivacyApi(string connectionString, PrivateLibraries libraries)
    {
        this.connectionString = connectionString;
        Libraries = libraries;
        var database = new NpgsqlConnectionStringBuilder(connectionString);
        host = new ApiWebHost(web => web
            .UseEnvironment("Production")
            .UseSetting("POSTGRES_CONNECTION:HOST", database.Host)
            .UseSetting("POSTGRES_CONNECTION:PORT", database.Port.ToString(CultureInfo.InvariantCulture))
            .UseSetting("POSTGRES_CONNECTION:DBNAME", database.Database)
            .UseSetting("POSTGRES_CONNECTION:USER", database.Username)
            .UseSetting("POSTGRES_CONNECTION:PASSWORD", database.Password)
            .UseSetting("Logging:LogLevel:Default", "Warning")
            .UseSetting("PasswordPolicy:CheckPwnedPasswords", "false")
            .UseSetting("Login:FailureFloorMilliseconds", "0")
            .UseSetting("RateLimit:SensitivePermitLimit", "1000")
            .ConfigureTestServices(services => services.AddSingleton<IProxyStore>(new ProxyStore(libraries.Files))));
    }

    public PrivateLibraries Libraries { get; }

    public static async Task<PrivacyApi> StartAsync(PostgresServer server, CancellationToken ct)
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(ct);
        var libraries = new PrivateLibraries();
        await libraries.SeedAsync(connectionString, ct);
        return new PrivacyApi(connectionString, libraries);
    }

    /// <summary>Sends every attempt as one caller, and tells each that ends otherwise than it must.</summary>
    /// <param name="attempts">The attempts, in order.</param>
    /// <param name="caller">The signed-in user, or null for a signed-out caller.</param>
    /// <param name="expected">The caller's answer to an attempt.</param>
    /// <param name="rows">What the attempts must do to the owner's rows.</param>
    /// <param name="ct">Cancels the requests.</param>
    public async Task<IReadOnlyList<string>> TryAsync(
        IReadOnlyList<RouteAttempt> attempts, Guid? caller, Func<RouteAttempt, Answer> expected, OwnersRows rows, CancellationToken ct)
    {
        List<string> problems = [];
        var before = await Libraries.OwnersRowsAsync(connectionString, ct);
        foreach (var attempt in attempts)
        {
            using var response = await SendAsync(attempt, caller, ct);
            var answer = $"{response.Headers}{response.Content.Headers}{await BodyAsync(response, ct)}";
            var after = await Libraries.OwnersRowsAsync(connectionString, ct);
            var changed = !before.SequenceEqual(after);
            var mustChange = rows == OwnersRows.ChangedByEveryWrite && attempt.Method != HttpMethod.Get && response.IsSuccessStatusCode;

            if (response.StatusCode != expected(attempt).Status)
                problems.Add($"{attempt.Route} ({attempt.Path}): {response.StatusCode}, not {expected(attempt).Status}");
            problems.AddRange(ProblemsOf(answer, expected(attempt), caller).Select(problem => $"{attempt.Route} ({attempt.Path}): {problem}"));
            if (rows != OwnersRows.NotCompared && changed != mustChange)
                problems.Add($"{attempt.Route} ({attempt.Path}): {(changed ? "changed" : "did not change")} the owner's rows");
            before = after;
        }

        return problems;
    }

    public ValueTask DisposeAsync() => host.DisposeAsync();

    private IEnumerable<string> ProblemsOf(string answer, Answer expected, Guid? caller)
    {
        var traces = Libraries.TracesIn(answer);
        var sees = traces.Select(trace => trace.Name).Distinct().Order(StringComparer.Ordinal).ToList();
        if (!sees.SequenceEqual(expected.Sees.Order(StringComparer.Ordinal)))
            yield return $"sees [{string.Join(", ", sees)}], not [{string.Join(", ", expected.Sees)}]";
        foreach (var missing in expected.Holds.Where(text => !answer.Contains(text, StringComparison.Ordinal)))
            yield return $"lacks {missing}";
        if (caller == Libraries.Admin && traces.Any(trace => trace.Kind != TraceKind.Hash))
            yield return "shows an admin more than a hash (ADR 0033)";
    }

    private async Task<HttpResponseMessage> SendAsync(RouteAttempt attempt, Guid? caller, CancellationToken ct)
    {
        using var client = host.Server.CreateClient();
        using var request = new HttpRequestMessage(attempt.Method, $"/api/v1/{attempt.Path}");
        if (attempt.Body is { } body)
            request.Content = JsonContent.Create(body, body.GetType());
        if (caller is { } user)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(user, ct));
        if (attempt.Path.EndsWith("/events", StringComparison.Ordinal))
            request.Headers.Add("Last-Event-ID", "1970-01-01T00:00:00Z");
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
    }

    private async Task<string> TokenAsync(Guid user, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        return host.Services.GetRequiredService<IJwtFactory>().Create(await db.Users.SingleAsync(u => u.Id == user, ct));
    }

    private async Task<string> BodyAsync(HttpResponseMessage response, CancellationToken ct)
        => response.Content.Headers.ContentType?.MediaType == "text/event-stream"
            ? await EveryWorkItemEventAsync(response, ct).WaitAsync(Timeline.DefaultSilenceLimit, ct)
            : await response.Content.ReadAsStringAsync(ct);

    /// <summary>Reads the stream up to one event per stored item.</summary>
    /// <param name="response">The stream's response.</param>
    /// <param name="ct">Cancels the read.</param>
    private async Task<string> EveryWorkItemEventAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var db = PostgresServer.Context(connectionString);
        var items = await db.WorkItems.CountAsync(ct);
        var read = new StringBuilder();
        var stream = SseParser.Create(await response.Content.ReadAsStreamAsync(ct));
        await foreach (var item in stream.EnumerateAsync(ct).Take(items).WithCancellation(ct))
            read.Append(item.EventId).AppendLine(item.Data);
        return read.ToString();
    }
}
