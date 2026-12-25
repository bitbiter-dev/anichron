using static Anichron.Tools.GhCli;

namespace Anichron.Tools.UiMutation;

/// <summary><see cref="IActions"/> on the shared <see cref="GhCli"/>.</summary>
/// <param name="gh">Runs <c>gh</c>.</param>
internal sealed class ActionsPort(GhCli gh) : IActions
{
    private const string actions = "repos/{owner}/{repo}/actions";

    public async Task<IReadOnlyList<Artifact>> ArtifactsAsync(string name, CancellationToken ct)
        => OwnBranches(await gh.JsonAsync<ArtifactList>(["api", $"{actions}/artifacts?name={name}&per_page=100"], SnakeCase, ct));

    public async Task<IReadOnlyList<Artifact>> RunArtifactsAsync(long run, string name, CancellationToken ct)
        => OwnBranches(await gh.JsonAsync<ArtifactList>(["api", $"{actions}/runs/{Argument(run)}/artifacts?name={name}"], SnakeCase, ct));

    public async Task<DateTimeOffset?> RunStartedAsync(long run, CancellationToken ct)
        => (await gh.JsonAsync<RunView>(["api", $"{actions}/runs/{Argument(run)}"], SnakeCase, ct)).RunStartedAt;

    public async Task<IReadOnlyList<long>> WorkflowRunsAsync(string workflow, CancellationToken ct)
        => [.. (await gh.JsonAsync<RunList>(["api", $"{actions}/workflows/{workflow}/runs?per_page=20"], SnakeCase, ct)).WorkflowRuns.Select(run => run.Id)];

    public Task<bool> DownloadAsync(Artifact artifact, string directory, CancellationToken ct)
        => gh.SucceedsAsync(["run", "download", Argument(artifact.WorkflowRun.Id), "--name", artifact.Name, "--dir", directory], ct);

    private static IReadOnlyList<Artifact> OwnBranches(ArtifactList list)
        => [.. from artifact in list.Artifacts
               let run = artifact.WorkflowRun
               where run is not null && run.HeadRepositoryId == run.RepositoryId
               select new Artifact(artifact.Id, artifact.Name, artifact.Expired, artifact.CreatedAt, new ArtifactRun(run.Id, run.HeadBranch, run.HeadSha))];

    private sealed record ArtifactList(IReadOnlyList<ArtifactJson> Artifacts);

    private sealed record ArtifactJson(long Id, string Name, bool Expired, DateTimeOffset? CreatedAt, ArtifactRunJson? WorkflowRun);

    private sealed record ArtifactRunJson(long Id, long RepositoryId, string? HeadBranch, string? HeadSha, long? HeadRepositoryId = null);

    private sealed record RunView(DateTimeOffset? RunStartedAt = null);

    private sealed record RunList(IReadOnlyList<RunId> WorkflowRuns);

    private sealed record RunId(long Id);
}
