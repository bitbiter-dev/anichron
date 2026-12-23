using System.Text.Json.Serialization;
using static Anichron.Tools.GhCli;

namespace Anichron.Tools.UiMutation;

/// <summary><see cref="IActions"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class ActionsPort(GhCli gh) : IActions
{
    private const string actions = "repos/{owner}/{repo}/actions";

    public async Task<IReadOnlyList<Artifact>> ArtifactsAsync(string name, CancellationToken ct)
        => (await gh.JsonAsync<ArtifactList>(["api", $"{actions}/artifacts?name={name}&per_page=100"], SnakeCase, ct)).Artifacts;

    public async Task<IReadOnlyList<Artifact>> RunArtifactsAsync(long run, string name, CancellationToken ct)
        => (await gh.JsonAsync<ArtifactList>(["api", $"{actions}/runs/{Argument(run)}/artifacts?name={name}"], SnakeCase, ct)).Artifacts;

    public async Task<DateTimeOffset?> RunStartedAsync(long run, CancellationToken ct)
        => (await gh.JsonAsync<RunView>(["api", $"{actions}/runs/{Argument(run)}"], SnakeCase, ct)).RunStartedAt;

    public async Task<IReadOnlyList<long>> WorkflowRunsAsync(string workflow, CancellationToken ct)
        => [.. (await gh.JsonAsync<RunList>(["api", $"{actions}/workflows/{workflow}/runs?per_page=20"], SnakeCase, ct)).WorkflowRuns.Select(run => run.Id)];

    public async Task<bool> DownloadAsync(Artifact artifact, string directory, CancellationToken ct)
        => artifact.WorkflowRun is { } run
            && await gh.SucceedsAsync(["run", "download", Argument(run.Id), "--name", artifact.Name, "--dir", directory], ct);

    private sealed record ArtifactList([property: JsonRequired] IReadOnlyList<Artifact> Artifacts);

    private sealed record RunView(DateTimeOffset? RunStartedAt);

    private sealed record RunList([property: JsonRequired] IReadOnlyList<RunId> WorkflowRuns);

    private sealed record RunId(long Id);
}
