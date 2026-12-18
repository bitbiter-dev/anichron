using Anichron.Tools.Processes;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Anichron.Tools.UiMutation;

/// <summary>Reads GitHub Actions through <c>gh</c>, for the repository <paramref name="workingDirectory"/> is in.</summary>
/// <param name="runner">Starts the processes.</param>
/// <param name="workingDirectory">A directory in the checkout.</param>
internal sealed class ActionsCli(IProcessRunner runner, string workingDirectory) : IActions
{
    private const string repository = "repos/{owner}/{repo}/actions";

    private static JsonSerializerOptions Json => new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public async Task<IReadOnlyList<Artifact>> ArtifactsAsync(string name)
        => (await ApiAsync<ArtifactList>($"{repository}/artifacts?name={name}&per_page=100")).Artifacts;

    public async Task<IReadOnlyList<Artifact>> RunArtifactsAsync(long run, string name)
        => (await ApiAsync<ArtifactList>($"{repository}/runs/{Text(run)}/artifacts?name={name}")).Artifacts;

    public async Task<DateTimeOffset?> RunStartedAsync(long run)
        => (await ApiAsync<RunView>($"{repository}/runs/{Text(run)}")).RunStartedAt;

    public async Task<IReadOnlyList<long>> WorkflowRunsAsync(string workflow)
        => [.. (await ApiAsync<RunList>($"{repository}/workflows/{workflow}/runs?per_page=20")).WorkflowRuns.Select(run => run.Id)];

    public async Task<bool> DownloadAsync(Artifact artifact, string directory)
    {
        if (artifact.WorkflowRun is not { } run)
            return false;
        var result = await runner.RunAsync(
            "gh", ["run", "download", Text(run.Id), "--name", artifact.Name, "--dir", directory], workingDirectory, CancellationToken.None);
        return result.ExitCode == 0 && new BaselineFiles(directory).Exists;
    }

    private static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);

    private async Task<T> ApiAsync<T>(string path)
    {
        var result = await runner.RunAsync("gh", ["api", path], workingDirectory, CancellationToken.None);
        if (result.ExitCode != 0)
            throw new ActionsException($"gh api {path}: {result.StandardError.TrimEnd()}");
        try
        {
            return JsonSerializer.Deserialize<T>(result.StandardOutput, Json)
                ?? throw new ActionsException($"gh api {path} answered null");
        }
        catch (JsonException e)
        {
            throw new ActionsException($"gh api {path}: {e.Message}");
        }
    }

    private sealed record ArtifactList([property: JsonRequired] IReadOnlyList<Artifact> Artifacts);

    private sealed record RunView(DateTimeOffset? RunStartedAt);

    private sealed record RunList([property: JsonRequired] IReadOnlyList<RunId> WorkflowRuns);

    private sealed record RunId(long Id);
}
