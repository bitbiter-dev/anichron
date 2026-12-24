using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

/// <summary>
/// Keys typed ahead: <c>\n</c> is Enter, <see cref="Tick"/> a tick that passes with no key, and an action runs when the
/// keys reach it; one that signals ends the read it runs in. A read past the last key is the end of the input.
/// </summary>
/// <param name="steps">Strings of keys and actions, in order.</param>
internal sealed class ScriptedKeys(params object[] steps) : IKeys
{
    public const char Tick = '⏱';

    private readonly Queue<object> queue = new(steps.SelectMany(step => step is string keys ? keys.Select(c => (object)c) : [step]));

    public Task<Keystroke> ReadKeyAsync(TimeSpan? timeout, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        while (queue.TryDequeue(out var next))
        {
            if (next is Action action)
            {
                action();
                ct.ThrowIfCancellationRequested();
            }

            if (next is Tick && timeout is not null)
                return Task.FromResult(Keystroke.Timeout);
            if (next is char key and not Tick)
                return Task.FromResult(Keystroke.Of(key));
        }

        return Task.FromResult(Keystroke.End);
    }

    public async Task<string?> ReadLineAsync(CancellationToken ct)
    {
        var line = "";
        while (await ReadKeyAsync(null, ct) is { Ended: false } read)
        {
            if (read.IsEnter)
                return line;
            line += read.Key;
        }

        return null;
    }
}

/// <summary>
/// A testbed that records each call: <c>fast</c> and <c>normal</c> flip the knobs <c>status</c> prints, a command in
/// <see cref="Failing"/> fails, <c>pull</c> answers <see cref="Pulled"/> (default: the running build) and
/// <c>reload</c> makes it the build.
/// </summary>
internal sealed class FakeTestbed : ITestbed
{
    public static JsonObject Commands => new() { ["fast"] = 0, ["normal"] = 0, ["expire-session"] = 1, ["unlock"] = 0, ["due"] = 1, ["delete"] = 0 };

    public static JsonArray Cases => ["undated"];

    public List<string> Calls { get; } = [];

    public HashSet<string> Failing { get; } = [];

    public string Build { get; set; } = /*lang=json,strict*/ """{"api":{"image":"api:edge","revision":"abc"},"worker":{"image":"worker:edge","revision":null}}""";

    public string? Pulled { get; set; }

    public Action<string>? OnRun { get; set; }

    public string Path => "/repo/scripts/testbed.sh";

    public bool Fast { get; set; }

    /// <summary>The knobs <c>status</c> prints while <see cref="Fast"/>.</summary>
    public JsonObject Knobs { get; } = new() { ["JWT__ACCESSTOKENMINUTES"] = "1" };

    /// <summary>The calls but status, pull, phone and logs, joined by commas.</summary>
    public string Changes => string.Join(',', Calls.Where(c => c is not ("status" or "pull" or "phone") && !c.StartsWith("logs ", StringComparison.Ordinal)));

    public Task<JsonObject?> CommandsAsync(CancellationToken ct)
        => Task.FromResult(Failing.Contains("arities") ? null : (JsonObject?)Commands);

    public Task<JsonArray?> CasesAsync(CancellationToken ct)
        => Task.FromResult(Failing.Contains("cases") ? null : (JsonArray?)Cases);

    public Task<JsonObject?> StatusAsync(CancellationToken ct)
    {
        Calls.Add("status");
        if (Failing.Contains("status"))
            return Task.FromResult<JsonObject?>(null);

        return Task.FromResult<JsonObject?>(new JsonObject
        {
            ["build"] = JsonNode.Parse(Build),
            ["knobs"] = Fast ? Knobs.DeepClone() : new JsonObject(),
        });
    }

    public Task<JsonObject?> PullAsync(CancellationToken ct)
    {
        Calls.Add("pull");
        if (Failing.Contains("pull"))
            return Task.FromResult<JsonObject?>(null);
        return Task.FromResult(JsonNode.Parse(Pulled ?? Build) as JsonObject);
    }

    /// <summary>Writes a failure asynchronously and other output synchronously, as a real testbed's output may come.</summary>
    /// <param name="command">The command.</param>
    /// <param name="output">Its output.</param>
    /// <param name="ct">A signal.</param>
    public async Task<bool> RunAsync(IReadOnlyList<string> command, TextWriter output, CancellationToken ct)
    {
        var line = string.Join(' ', command);
        Calls.Add(line);
        OnRun?.Invoke(line);
        if (Failing.Contains(command[0]))
        {
            await output.WriteAsync($"{command[0]} failed\n".AsMemory(), ct);
            return false;
        }

        if (command[0] is "fast" or "normal")
            Fast = command[0] == "fast";
        if (command[0] == "expire-session")
            Expired(output, command[1]);
        if (command[0] == "reload")
            Build = Pulled!;

        return true;
    }

    private static void Expired(TextWriter output, string user) => output.Write($"expired 1 of {user}'s sessions\n");

    public Task<(bool Read, string Logs)> LogsAsync(string since, string until, CancellationToken ct)
    {
        Calls.Add($"logs {since} {until}");
        return Task.FromResult(Failing.Contains("logs") ? (false, "logs failed\n") : (true, $"log {since} {until}\n"));
    }
}

/// <summary>The checkout, as far as the wizard asks it how far the build is behind master.</summary>
internal sealed class FakeHandsOnGit : IHandsOnGit
{
    public List<string> Calls { get; } = [];

    public bool FetchFails { get; set; }

    public int? Behind { get; set; } = 0;

    public async Task<bool> FetchMasterAsync(CancellationToken ct)
    {
        await Task.Yield();
        Calls.Add("fetch");
        return !FetchFails;
    }

    public async Task<int?> CommitsBehindMasterAsync(string revision, CancellationToken ct)
    {
        await Task.Yield();
        Calls.Add($"behind {revision}");
        return Behind;
    }
}
