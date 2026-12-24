using Anichron.Tools.Processes;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.HandsOn;

/// <summary>The running testbed, <c>scripts/testbed.sh</c>.</summary>
internal interface ITestbed
{
    /// <summary>The script's path, as messages name it.</summary>
    string Path { get; }

    /// <summary>The commands a check may run, each with its number of arguments, or <c>null</c> when unreadable.</summary>
    /// <param name="ct">A signal.</param>
    Task<JsonObject?> CommandsAsync(CancellationToken ct);

    /// <summary>The ids of the checklist's cases, or <c>null</c> when unreadable.</summary>
    /// <param name="ct">A signal.</param>
    Task<JsonArray?> CasesAsync(CancellationToken ct);

    /// <summary><c>{build, knobs}</c>, or <c>null</c> when unreadable.</summary>
    /// <param name="ct">A signal.</param>
    Task<JsonObject?> StatusAsync(CancellationToken ct);

    /// <summary>Pulls the latest build: <c>{api, worker}</c>, or <c>null</c> when it failed.</summary>
    /// <param name="ct">A signal.</param>
    Task<JsonObject?> PullAsync(CancellationToken ct);

    /// <summary>Runs one command, its output to <paramref name="output"/> as it comes; whether it succeeded.</summary>
    /// <param name="command">The command and its arguments.</param>
    /// <param name="output">Where its output goes.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> RunAsync(IReadOnlyList<string> command, TextWriter output, CancellationToken ct);

    /// <summary>The API's and Worker's logs between two UTC times, and whether they could be read.</summary>
    /// <param name="since">The first time.</param>
    /// <param name="until">The last time.</param>
    /// <param name="ct">A signal.</param>
    Task<(bool Read, string Logs)> LogsAsync(string since, string until, CancellationToken ct);
}

/// <summary>The testbed through its script.</summary>
/// <param name="runner">Runs it.</param>
/// <param name="path">The script.</param>
/// <param name="root">The checkout's root, where it runs.</param>
internal sealed class TestbedCli(IProcessRunner runner, string path, string root) : ITestbed
{
    public string Path => path;

    public Task<JsonObject?> CommandsAsync(CancellationToken ct) => JsonAsync<JsonObject>(["arities"], ct);

    public Task<JsonArray?> CasesAsync(CancellationToken ct) => JsonAsync<JsonArray>(["cases"], ct);

    public Task<JsonObject?> StatusAsync(CancellationToken ct) => JsonAsync<JsonObject>(["status"], ct);

    public Task<JsonObject?> PullAsync(CancellationToken ct) => JsonAsync<JsonObject>(["pull"], ct);

    public async Task<bool> RunAsync(IReadOnlyList<string> command, TextWriter output, CancellationToken ct)
        => await runner.StreamAsync(path, command, root, output, ct) == 0;

    public async Task<(bool Read, string Logs)> LogsAsync(string since, string until, CancellationToken ct)
    {
        await using var logs = new StringWriter();
        var code = await runner.StreamAsync(path, ["logs", since, until], root, logs, ct);
        return (code == 0, logs.ToString());
    }

    private async Task<T?> JsonAsync<T>(IReadOnlyList<string> arguments, CancellationToken ct)
        where T : JsonNode
    {
        var result = await runner.RunAsync(path, arguments, root, ct);
        if (result.ExitCode != 0)
            return null;
        try
        {
            return JsonNode.Parse(result.StandardOutput) as T;
        }
        // Stryker disable once Block
        catch (JsonException)
        {
            return null;
        }
    }
}
