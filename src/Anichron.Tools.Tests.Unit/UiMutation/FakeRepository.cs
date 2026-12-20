using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

internal sealed class FakeRepository(string root) : IRepository
{
    public string Head { get; set; } = "head";

    public string HeadTree { get; set; } = "tree";

    public bool HasParent { get; set; } = true;

    public Dictionary<string, string> MergeBases { get; } = new() { ["base"] = "base" };

    /// <summary>The paths, relative to the root, the working tree changed since each commit.</summary>
    public Dictionary<string, List<string>> Changed { get; } = [];

    /// <summary>The commits this checkout has: each one's depth, and whether it is an ancestor of HEAD.</summary>
    public Dictionary<string, (int Depth, bool Ancestor)> Commits { get; } = new() { ["base"] = (1, true) };

    /// <summary>Each commit's setup fingerprint; when not set, HEAD's for <c>HEAD^</c>, else <c>fingerprint-&lt;commit&gt;</c>.</summary>
    public Dictionary<string, string> Fingerprints { get; } = [];

    /// <summary>Each commit's lockfile; none when not set.</summary>
    public Dictionary<string, string> Lockfiles { get; } = [];

    /// <summary>The working tree's lockfile; none when not set.</summary>
    public string? WorkingLockfile { get; set; }

    public bool SetupDirty { get; set; }

    /// <summary>The (from, to, first path) triples whose paths differ.</summary>
    public HashSet<(string From, string To, string Path)> Differences { get; } = [];

    public List<string> Tracked { get; } = [];

    /// <summary>The diff of each file, by its absolute path, against the source it was measured on.</summary>
    public Dictionary<string, string> Diffs { get; } = [];

    public List<string> Calls { get; } = [];

    public Task<string> TopLevelAsync(CancellationToken ct) => AnswerAsync(root, ct);

    public Task<string?> MergeBaseAsync(string reference, CancellationToken ct) => AnswerAsync(MergeBases.GetValueOrDefault(reference), ct);

    public Task<IReadOnlyList<string>> ChangedAsync(string mergeBase, IReadOnlyList<string> pathspecs, bool deleted, CancellationToken ct)
    {
        deleted.Should().BeTrue();
        Calls.Add($"changed {mergeBase}");
        return AnswerAsync<IReadOnlyList<string>>(
            [.. Changed.GetValueOrDefault(mergeBase, []).Where(file => pathspecs.Any(path => file == path || file.StartsWith($"{path}/", StringComparison.Ordinal)))], ct);
    }

    public Task<bool> HasCommitAsync(string sha, CancellationToken ct) => AnswerAsync(sha == "HEAD" || (sha == "HEAD^" && HasParent) || Commits.ContainsKey(sha), ct);

    public Task<string> FingerprintAsync(string commit, IReadOnlyList<string> paths, IReadOnlyList<string> appended, CancellationToken ct)
    {
        paths.Should().Equal(MeasurementSetup.Files);
        var resolved = commit == "HEAD" ? Head : commit;
        if (Fingerprints.TryGetValue(resolved, out var fingerprint))
            return AnswerAsync(fingerprint, ct);
        return commit == "HEAD^" ? FingerprintAsync("HEAD", paths, appended, ct) : AnswerAsync($"fingerprint-{resolved}", ct);
    }

    public Task<string?> ShowAsync(string commit, string path, CancellationToken ct)
    {
        path.Should().Be(MeasurementSetup.Lockfile);
        return AnswerAsync(Lockfiles.GetValueOrDefault(commit), ct);
    }

    public Task<string?> WorkingTextAsync(string path, CancellationToken ct)
    {
        path.Should().Be(MeasurementSetup.Lockfile);
        return AnswerAsync(WorkingLockfile, ct);
    }

    public Task<bool> IsDirtyAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        paths.Should().Equal(MeasurementSetup.Files);
        return AnswerAsync(SetupDirty, ct);
    }

    Task<string> IRepository.HeadAsync(CancellationToken ct) => AnswerAsync(Head, ct);

    Task<string> IRepository.HeadTreeAsync(CancellationToken ct) => AnswerAsync(HeadTree, ct);

    Task<bool> IRepository.HasParentAsync(CancellationToken ct) => AnswerAsync(HasParent, ct);

    public Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct) => AnswerAsync(Commits.TryGetValue(sha, out var commit) && commit.Ancestor, ct);

    public Task<int> DepthAsync(string sha, CancellationToken ct) => AnswerAsync(Commits[sha].Depth, ct);

    public Task<bool> DiffersAsync(string from, string to, IReadOnlyList<string> paths, CancellationToken ct)
        => AnswerAsync(Differences.Contains((from, to, paths[0])), ct);

    Task<IReadOnlyList<string>> IRepository.TrackedAsync(string path, CancellationToken ct)
    {
        path.Should().Be("src/Anichron.UI/src");
        return AnswerAsync<IReadOnlyList<string>>(Tracked, ct);
    }

    public Task<string> DiffFilesAsync(string before, string after, CancellationToken ct)
    {
        File.Exists(before).Should().BeTrue();
        return AnswerAsync(Diffs[after], ct);
    }

    public FakeRepository Commit(string sha, int depth = 1, bool ancestor = true)
    {
        Commits[sha] = (depth, ancestor);
        return this;
    }

    public FakeRepository ChangedInUi(string commit, params string[] paths)
    {
        Changed.TryAdd(commit, []);
        Changed[commit].AddRange(paths.Select(path => $"{UiPaths.UiDirectory}/{path}"));
        return this;
    }

    private static Task<T> AnswerAsync<T>(T value, CancellationToken ct) => ct.IsCancellationRequested ? Task.FromCanceled<T>(ct) : Task.FromResult(value);
}
