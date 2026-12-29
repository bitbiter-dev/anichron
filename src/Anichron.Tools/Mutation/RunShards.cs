using Anichron.Tools.Stryker;

namespace Anichron.Tools.Mutation;

/// <summary>
/// The entries of CI's plan for one project's run: one, or a shard each of whole files when the run mutates more source
/// lines than one job takes.
/// </summary>
/// <param name="git">Lists the project's files.</param>
/// <param name="src">The checkout's <c>src/</c>.</param>
/// <param name="setup">Its setup.</param>
internal sealed class RunShards(IMutationGit git, string src, MutationSetup setup)
{
    private const int maxLines = 4000;

    /// <summary>A whole run. Its first shard excludes the other shards' files, so it takes a file the listing missed.</summary>
    /// <param name="project">The project.</param>
    /// <param name="reason">Why it runs whole.</param>
    /// <param name="ct">A signal.</param>
    public async Task<IReadOnlyList<PlanEntry>> WholeAsync(string project, string reason, CancellationToken ct)
    {
        var later = Later(await MutatedAsync(project, ct));
        string[] all = ["--project", Path.GetFileName(project)];
        return Entries(project, reason, later.Count == 0 ? all : [.. all, .. setup.Without(later.SelectMany(files => files))], null, later);
    }

    /// <summary>
    /// A scoped run. Its first shard names every file no other shard takes, those the listing left out included, and has to
    /// mutate only the listed ones.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="files">The files it mutates, relative to <c>src/</c>.</param>
    /// <param name="ct">A signal.</param>
    public async Task<IReadOnlyList<PlanEntry>> ScopedAsync(string project, IReadOnlyCollection<string> files, CancellationToken ct)
    {
        var mutated = (await MutatedAsync(project, ct)).Intersect(files).ToList();
        var later = Later(mutated);
        var taken = later.SelectMany(shard => shard).ToList();
        return Entries(project, null, Sweep.Of(project, setup, files.Except(taken)).Args, [.. mutated.Except(taken)], later);
    }

    private async Task<IEnumerable<string>> MutatedAsync(string project, CancellationToken ct)
        => (await git.TrackedAsync([MutationOptions.Src + MutationSetup.FolderOf(project), .. setup.Unmutated], ct))
            .Select(path => path[MutationOptions.Src.Length..])
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) && File.Exists(Path.Combine(src, file)));

    private IReadOnlyList<IReadOnlyList<string>> Later(IEnumerable<string> files) => ShardSplit.Of(files.Select(Estimate), maxLines).Split;

    private FileEstimate Estimate(string file)
    {
        var lines = File.ReadLines(Path.Combine(src, file)).Count();
        return new FileEstimate(file, lines, lines);
    }

    private List<PlanEntry> Entries(
        string project, string? reason, IReadOnlyList<string> firstArgs, IReadOnlyList<string>? firstMutates, IReadOnlyList<IReadOnlyList<string>> later)
    {
        var count = later.Count + 1;
        return
        [
            PlanEntry.Of(project, later.Count == 0 ? null : ShardName.Part(1, count), firstArgs, reason, firstMutates),
            .. later.Select((files, index) => PlanEntry.Of(project, ShardName.Part(index + 2, count), Sweep.Of(project, setup, files).Args, reason, files)),
        ];
    }
}
