using Anichron.Tools.Dod;

namespace Anichron.Tools.Tests.Unit.Dod;

/// <summary>A worktree at <see cref="Head"/> whose files, ancestry, diff and later changes are set by hand.</summary>
internal sealed class FakeDodGit : IDodGit
{
    public const string Head = "1111111111111111111111111111111111111111";

    public const string Base = "2222222222222222222222222222222222222222";

    /// <summary>The files at each revision.</summary>
    public Dictionary<string, Dictionary<string, string>> Files { get; } = new() { [Head] = [], [Base] = [], [IDodGit.WorkingTree] = [] };

    public HashSet<string> Ancestors { get; } = [];

    /// <summary>The PR's diff.</summary>
    public string Diff { get; set; } = "";

    /// <summary>What follows each sha.</summary>
    public Dictionary<string, List<Change>> After { get; } = [];

    public string HeadSha { get; set; } = Head;

    /// <summary>HEAD's merge-base with origin/master, or <c>null</c> for none.</summary>
    public string? MergeBase { get; set; } = Base;

    public Task<string> HeadAsync(CancellationToken ct) => Task.FromResult(HeadSha);

    public Task<string?> MergeBaseAsync(string reference, CancellationToken ct)
    {
        reference.Should().Be("origin/master");
        return Task.FromResult(MergeBase);
    }

    public Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct) => Task.FromResult(Ancestors.Contains(sha));

    public Task<string?> ShowAsync(string revision, string path, CancellationToken ct)
        => Task.FromResult(Files.GetValueOrDefault(revision)?.GetValueOrDefault(path));

    public Task<IReadOnlyList<string>> ListAsync(string revision, string directory, CancellationToken ct)
    {
        IReadOnlyList<string> paths = [.. Files[revision].Keys.Where(path => directory == "." || path.StartsWith($"{directory}/", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        return Task.FromResult(paths);
    }

    public Task<string> DiffAsync(string baseSha, string head, CancellationToken ct)
    {
        baseSha.Should().Be(Base);
        head.Should().Be(Head);
        return Task.FromResult(Diff);
    }

    public Task<IReadOnlyList<Change>> ChangesAfterAsync(string sha, CancellationToken ct)
    {
        IReadOnlyList<Change> changes = After.GetValueOrDefault(sha) ?? [];
        return Task.FromResult(changes);
    }

    /// <summary>A diff git would write of <paramref name="files"/>, each with its added lines.</summary>
    /// <param name="files">Each path and its added lines.</param>
    public static string DiffOf(params (string Path, string[] Added)[] files)
        => string.Concat(files.Select(file =>
            $"diff --git a/{file.Path} b/{file.Path}\nindex 0000000..1111111 100644\n--- a/{file.Path}\n+++ b/{file.Path}\n@@ -1 +1,{file.Added.Length} @@\n{string.Concat(file.Added.Select(line => $"+{line}\n"))}"));
}

/// <summary>A PR, its issues and the bodies written.</summary>
internal sealed class FakeDodGitHub : IDodGitHub
{
    public PullRequest PullRequest { get; set; } = new(FakeDodGit.Head, "feat(x): A thing (#7)", "Closes #7.", [], []);

    public Dictionary<int, Issue> Issues { get; } = [];

    public List<string> Edits { get; } = [];

    public Task<PullRequest> PullRequestAsync(int number, CancellationToken ct)
    {
        number.Should().Be(42);
        return Task.FromResult(PullRequest);
    }

    public Task<Issue> IssueAsync(int number, CancellationToken ct) => Task.FromResult(Issues[number]);

    public Task EditBodyAsync(int number, string body, CancellationToken ct)
    {
        number.Should().Be(42);
        Edits.Add(body);
        return Task.CompletedTask;
    }
}
