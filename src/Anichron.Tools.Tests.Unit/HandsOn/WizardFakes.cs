using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

/// <summary>
/// A testbed that records each call: <c>fast</c> and <c>normal</c> flip the knobs <c>status</c> prints, a command in
/// <see cref="Failing"/> fails, <c>pull</c> answers <see cref="Pulled"/> (default: the running build) and
/// <c>reload</c> makes it the build.
/// </summary>
internal sealed class FakeTestbed : ITestbed
{
    public static JsonObject Commands => new() { ["fast"] = 0, ["normal"] = 0, ["expire-session"] = 1, ["unlock"] = 0, ["due"] = 1, ["delete"] = 0 };

    public static JsonArray Cases => ["undated", "burst"];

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
        if (command[0] == "links")
            await output.WriteAsync($"links to {string.Join(' ', command.Skip(1))}\n".AsMemory(), ct);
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

    /// <summary>The commits each revision has.</summary>
    public Dictionary<string, string[]> Commits { get; } = [];

    /// <summary>The checks' files each revision has.</summary>
    public Dictionary<string, CommittedChecks> Checks { get; } = [];

    /// <summary>Runs as a fetch, which may ask at the terminal, does.</summary>
    public Action OnFetch { get; set; } = () => { };

    public async Task<bool> FetchMasterAsync(CancellationToken ct)
    {
        await Task.Yield();
        OnFetch();
        Calls.Add("fetch");
        return !FetchFails;
    }

    public async Task<int?> CommitsBehindMasterAsync(string revision, CancellationToken ct)
    {
        await Task.Yield();
        Calls.Add($"behind {revision}");
        return Behind;
    }

    public async Task<bool> HasCommitAsync(string revision, string commit, CancellationToken ct)
    {
        await Task.Yield();
        Calls.Add($"has {revision} {commit}");
        return Commits.TryGetValue(revision, out var commits) && commits.Contains(commit);
    }

    public async Task<CommittedChecks?> ChecksAtAsync(string revision, CancellationToken ct)
    {
        await Task.Yield();
        Calls.Add($"checks {revision}");
        return Checks.GetValueOrDefault(revision);
    }
}

/// <summary>A repository with the <see cref="Issues"/> it was given; one it lacks fails as when GitHub is out of reach.</summary>
internal sealed class FakeHandsOnGitHub : IHandsOnGitHub
{
    public Dictionary<int, FindingIssue> Issues { get; } = [];

    /// <summary>The number of each issue asked for, in order.</summary>
    public List<int> Asked { get; } = [];

    public async Task<FindingIssue> IssueAsync(int number, CancellationToken ct)
    {
        Asked.Add(number);
        await Task.Yield();
        return Issues.TryGetValue(number, out var issue) ? issue : throw new GitHubException("issue view", "no such host", unreachable: true);
    }
}
