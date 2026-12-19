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

    public Task<string> RootAsync() => Task.FromResult(root);

    public Task<string?> MergeBaseAsync(string reference) => Task.FromResult(MergeBases.GetValueOrDefault(reference));

    public Task<IReadOnlyList<string>> ChangedSinceAsync(string commit, IReadOnlyList<string> paths)
    {
        Calls.Add($"changed {commit}");
        return Task.FromResult<IReadOnlyList<string>>(
            [.. Changed.GetValueOrDefault(commit, []).Where(file => paths.Any(path => file == path || file.StartsWith($"{path}/", StringComparison.Ordinal)))]);
    }

    public Task<bool> HasCommitAsync(string sha) => Task.FromResult(sha == "HEAD" || (sha == "HEAD^" && HasParent) || Commits.ContainsKey(sha));

    public Task<string> FingerprintAsync(string commit, IReadOnlyList<string> paths, IReadOnlyList<string> appended)
    {
        paths.Should().Equal(MeasurementSetup.Files);
        var resolved = commit == "HEAD" ? Head : commit;
        if (Fingerprints.TryGetValue(resolved, out var fingerprint))
            return Task.FromResult(fingerprint);
        return commit == "HEAD^" ? FingerprintAsync("HEAD", paths, appended) : Task.FromResult($"fingerprint-{resolved}");
    }

    public Task<string?> ShowAsync(string commit, string path)
    {
        path.Should().Be(MeasurementSetup.Lockfile);
        return Task.FromResult(Lockfiles.GetValueOrDefault(commit));
    }

    public Task<string?> WorkingTextAsync(string path)
    {
        path.Should().Be(MeasurementSetup.Lockfile);
        return Task.FromResult(WorkingLockfile);
    }

    public Task<bool> IsDirtyAsync(IReadOnlyList<string> paths)
    {
        paths.Should().Equal(MeasurementSetup.Files);
        return Task.FromResult(SetupDirty);
    }

    Task<string> IRepository.HeadAsync() => Task.FromResult(Head);

    Task<string> IRepository.HeadTreeAsync() => Task.FromResult(HeadTree);

    Task<bool> IRepository.HasParentAsync() => Task.FromResult(HasParent);

    public Task<bool> IsAncestorOfHeadAsync(string sha) => Task.FromResult(Commits.TryGetValue(sha, out var commit) && commit.Ancestor);

    public Task<int> DepthAsync(string sha) => Task.FromResult(Commits[sha].Depth);

    public Task<bool> DiffersAsync(string from, string to, IReadOnlyList<string> paths)
        => Task.FromResult(Differences.Contains((from, to, paths[0])));

    Task<IReadOnlyList<string>> IRepository.TrackedAsync(string path)
    {
        path.Should().Be("src/Anichron.UI/src");
        return Task.FromResult<IReadOnlyList<string>>(Tracked);
    }

    public Task<string> DiffFilesAsync(string before, string after)
    {
        File.Exists(before).Should().BeTrue();
        return Task.FromResult(Diffs[after]);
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
}
