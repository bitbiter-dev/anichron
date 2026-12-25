namespace Anichron.Tools.UiMutation;

/// <summary>The GitHub Actions reads the UI baseline needs. Each throws <see cref="GitHubException"/> when the call fails.</summary>
internal interface IActions
{
    /// <summary>The artifacts named <paramref name="name"/> of runs on the repository's own branches, never a fork's, newest first, of up to a hundred listed.</summary>
    /// <param name="name">The artifact name.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<Artifact>> ArtifactsAsync(string name, CancellationToken ct);

    /// <summary>Run <paramref name="run"/>'s artifacts named <paramref name="name"/>, none when it ran on a fork's branch.</summary>
    /// <param name="run">The workflow run.</param>
    /// <param name="name">The artifact name.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<Artifact>> RunArtifactsAsync(long run, string name, CancellationToken ct);

    /// <summary>When run <paramref name="run"/> started, or <c>null</c> when it does not say.</summary>
    /// <param name="run">The workflow run.</param>
    /// <param name="ct">A signal.</param>
    Task<DateTimeOffset?> RunStartedAsync(long run, CancellationToken ct);

    /// <summary>The newest runs of <paramref name="workflow"/>, newest first.</summary>
    /// <param name="workflow">The workflow file name.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<long>> WorkflowRunsAsync(string workflow, CancellationToken ct);

    /// <summary>Downloads <paramref name="artifact"/> into <paramref name="directory"/>; whether gh downloaded it. Never throws.</summary>
    /// <param name="artifact">The artifact.</param>
    /// <param name="directory">An empty directory.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> DownloadAsync(Artifact artifact, string directory, CancellationToken ct);
}

internal sealed record Artifact(long Id, string Name, bool Expired, DateTimeOffset? CreatedAt, ArtifactRun WorkflowRun);

internal sealed record ArtifactRun(long Id, string? HeadBranch, string? HeadSha);
