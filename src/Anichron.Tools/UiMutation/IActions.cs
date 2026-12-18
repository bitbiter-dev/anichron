namespace Anichron.Tools.UiMutation;

/// <summary>The GitHub Actions reads the UI baseline needs. Each throws <see cref="ActionsException"/> when the call fails.</summary>
internal interface IActions
{
    /// <summary>The repository's artifacts named <paramref name="name"/>, newest first, up to a hundred.</summary>
    /// <param name="name">The artifact name.</param>
    Task<IReadOnlyList<Artifact>> ArtifactsAsync(string name);

    /// <summary>Run <paramref name="run"/>'s artifacts named <paramref name="name"/>.</summary>
    /// <param name="run">The workflow run.</param>
    /// <param name="name">The artifact name.</param>
    Task<IReadOnlyList<Artifact>> RunArtifactsAsync(long run, string name);

    /// <summary>When run <paramref name="run"/> started, or <c>null</c> when it does not say.</summary>
    /// <param name="run">The workflow run.</param>
    Task<DateTimeOffset?> RunStartedAsync(long run);

    /// <summary>The newest runs of <paramref name="workflow"/>, newest first.</summary>
    /// <param name="workflow">The workflow file name.</param>
    Task<IReadOnlyList<long>> WorkflowRunsAsync(string workflow);

    /// <summary>Downloads <paramref name="artifact"/> into <paramref name="directory"/>; whether it holds an incremental report. Never throws.</summary>
    /// <param name="artifact">The artifact.</param>
    /// <param name="directory">An empty directory.</param>
    Task<bool> DownloadAsync(Artifact artifact, string directory);
}

internal sealed record Artifact(long Id, string Name, bool Expired, DateTimeOffset? CreatedAt, ArtifactRun? WorkflowRun);

internal sealed record ArtifactRun(long Id, string? HeadBranch, string? HeadSha);

/// <summary>A failed GitHub Actions read.</summary>
/// <param name="message">What failed.</param>
public sealed class ActionsException(string message) : Exception(message);
