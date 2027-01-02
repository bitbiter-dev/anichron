using Anichron.Tools.Terminal;
using System.Text.Json.Nodes;

namespace Anichron.Tools.HandsOn;

/// <summary>A build as the testbed's status and a report hold it, <c>{api, worker}</c>.</summary>
internal static class TestbedBuild
{
    public static IReadOnlyList<(string Key, string Name)> Services => [("api", "API"), ("worker", "Worker")];

    /// <summary>Each service with its short revision.</summary>
    /// <param name="build">The build.</param>
    public static string Named(JsonNode? build)
        => string.Join(", ", Services.Select(service => $"{service.Key} {(RevisionOf(build, service.Key) is { } revision ? string.Concat(revision.Take(7)) : "none")}"));

    public static string? RevisionOf(JsonNode? build, string service) => (string?)build?[service]?["revision"];

    /// <summary>The revision of each service; <c>null</c> for one that is not known.</summary>
    /// <param name="build">The build.</param>
    public static IReadOnlyList<string?> RevisionsOf(JsonNode? build) => [.. Services.Select(service => RevisionOf(build, service.Key))];
}

/// <summary>
/// Gets the testbed ready before a run's first check: its API and Worker must run, fast mode left on is offered to be
/// ended, and <c>scripts/testbed.sh phone</c> must succeed. A new run is offered the latest build and the baseline first.
/// </summary>
/// <param name="prompts">What it asks.</param>
/// <param name="keys">Lends git the terminal.</param>
/// <param name="testbed">The running testbed.</param>
/// <param name="commands">Runs the testbed's commands.</param>
/// <param name="git">The checkout, to tell how far the build is behind master.</param>
internal sealed class TestbedPreflight(Prompts prompts, IKeys keys, ITestbed testbed, TestbedCommands commands, IHandsOnGit git)
{
    /// <summary>Gets the testbed ready for a new run and returns the build it runs on.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The testbed can't be made ready.</exception>
    public async Task<JsonNode?> NewRunAsync(CancellationToken ct)
    {
        await LatestBuildAsync((await RunningAsync(ct))["build"], ct);
        await BaselineAsync(ct);
        var status = await RunningAsync(ct);
        await PrepareAsync(status, ct);
        return status["build"];
    }

    /// <summary>Gets the testbed ready for a resumed run, says when it runs another build than the report's, and returns that build.</summary>
    /// <param name="recorded">The report's build.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The testbed can't be made ready.</exception>
    public async Task<JsonNode?> ResumeAsync(JsonNode? recorded, CancellationToken ct)
    {
        var status = await RunningAsync(ct);
        if (!JsonNode.DeepEquals(status["build"], recorded))
            await prompts.SayAsync($"The testbed runs another build than the report records: {status["build"]!.ToJsonString()}\n");
        await PrepareAsync(status, ct);
        return status["build"];
    }

    private async Task<JsonObject> RunningAsync(CancellationToken ct)
    {
        var status = await testbed.StatusAsync(ct)
            ?? throw new ToolStopException("cannot read the testbed's status: run scripts/testbed.sh first");
        string[] stopped = [.. TestbedBuild.Services.Where(service => status["build"]?[service.Key] is null).Select(service => service.Name)];
        if (stopped.Length > 0)
        {
            throw new ToolStopException(
                $"the testbed's {string.Join(" and ", stopped)} {(stopped.Length > 1 ? "aren't" : "isn't")} running: "
                + "run scripts/testbed.sh first (a branch run with its DEVICE_API_IMAGE)");
        }

        return status;
    }

    private async Task LatestBuildAsync(JsonNode? running, CancellationToken ct)
    {
        await prompts.SayAsync("Pulling the latest build:\n");
        if (await testbed.PullAsync(ct) is not { } pulled)
        {
            await prompts.SayAsync("The latest build couldn't be checked; going on with the running one.\n");
            return;
        }

        var changed = pulled
            .Where(service => service.Value is not null)
            .Select(service => (service.Key, Running: TestbedBuild.RevisionOf(running, service.Key), Pulled: TestbedBuild.RevisionOf(pulled, service.Key)))
            .Where(service => service.Running != service.Pulled)
            .Select(service => $"  {service.Key}: {service.Running ?? "none"} running, {service.Pulled ?? "none"} pulled")
            .ToList();
        if (changed.Count > 0)
        {
            await prompts.SayAsync($"A newer build arrived:\n{string.Join('\n', changed)}\n");
            if (await OfferAsync("reload", "keep current", ct) && !await commands.RunAsync(["reload"], ct))
                throw new ToolStopException("the reload failed");
        }

        if (TestbedBuild.RevisionOf(pulled, "worker") is not { Length: > 0 } revision)
            return;
        if (await keys.LendAsync(() => git.FetchMasterAsync(ct)) && await git.CommitsBehindMasterAsync(revision, ct) is { } behind and > 0)
        {
            await prompts.SayAsync(behind == 1
                ? "edge is 1 commit behind origin/master; CI may still be publishing.\n"
                : $"edge is {behind} commits behind origin/master; CI may still be publishing.\n");
        }
    }

    private async Task BaselineAsync(CancellationToken ct)
    {
        while (await OfferAsync("baseline", "skip", ct) && !await commands.RunAsync(["baseline"], ct))
            await prompts.SayAsync("  the baseline failed\n");
    }

    private async Task PrepareAsync(JsonObject status, CancellationToken ct)
    {
        if (status["knobs"] is JsonObject { Count: > 0 } knobs)
        {
            await prompts.SayAsync($"The testbed is still in fast mode: {string.Join(", ", knobs.Select(knob => $"{knob.Key}={knob.Value}"))}\n");
            if (await OfferAsync("scripts/testbed.sh normal", "keep fast mode", ct) && !await commands.RunAsync(["normal"], ct))
                throw new ToolStopException("fast mode could not be ended");
        }

        if (!await commands.RunAsync(["phone"], ct))
            throw new ToolStopException("the testbed's URL can't be opened");
    }

    private async Task<bool> OfferAsync(string step, string without, CancellationToken ct)
        => (await prompts.ChooseAsync([Choice.Enter(step), new Choice('s', without)], ct)).IsEnter;
}
