using Anichron.Tools.Land;

namespace Anichron.Tools.Tests.Unit.Land;

/// <summary>
/// A worktree whose branch <c>feature</c> is at <see cref="Head"/>, pushed at <see cref="Remote"/>, with
/// origin/master ahead of it until merged in.
/// </summary>
/// <param name="events">Where what changed is recorded, beside GitHub's calls.</param>
internal sealed class FakeGit(List<string> events) : IGit
{
    private const int MaxCalls = 2000;

    private int calls;
    private int merges;

    public string? Branch { get; set; } = "feature";

    public bool Clean { get; set; } = true;

    public string Head { get; set; } = Shas.Head0;

    public string? Remote { get; set; } = Shas.Head0;

    public bool MasterAhead { get; set; } = true;

    public bool Conflicts { get; set; }

    public bool FetchFails { get; set; }

    public bool ReviewFails { get; set; }

    public bool PushFails { get; set; }

    /// <summary>Called as a push starts, before origin has it.</summary>
    public Action? OnPush { get; set; }

    public bool RemoteFails { get; set; }

    public bool HeadFails { get; set; }

    public bool OldHeadMergesCleanly { get; set; } = true;

    public HashSet<string> History { get; } = [Shas.Head0];

    public List<string> CommitsAfter { get; } = [];

    public List<string>? ResolvedMerges { get; set; } = [];

    public bool ChangeUnlisted { get; set; }

    public bool ShowFails { get; set; }

    public string TopLevel { get; set; } = "/repo/.claude/worktrees/feature";

    public string MainCheckout { get; set; } = "/repo";

    public bool TopLevelFails { get; set; }

    /// <summary>Runs as the clean-up starts, when it asks for the top level.</summary>
    public Action CleaningUp { get; set; } = () => { };

    public bool MainCheckoutFails { get; set; }

    public bool RemoveFails { get; set; }

    public bool DeleteFails { get; set; }

    public bool PruneFails { get; set; }

    public bool WorktreeRemoved { get; private set; }

    public bool BranchDeleted { get; private set; }

    /// <summary>Master merged in and pushed, so there is nothing to push.</summary>
    public void PushedAlready()
    {
        MasterAhead = false;
        Head = Shas.Of(2);
        Remote = Head;
        History.Add(Head);
    }

    public async Task<string?> BranchAsync(CancellationToken ct)
    {
        await CalledAsync();
        return Branch;
    }

    public async Task<bool> IsDirtyAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        paths.Should().BeEmpty();
        await CalledAsync();
        return !Clean;
    }

    public async Task<string> HeadAsync(CancellationToken ct)
    {
        await CalledAsync();
        return HeadFails ? throw new GitException("git rev-parse failed: broken") : Head;
    }

    public async Task<bool> FetchMasterAsync(CancellationToken ct)
    {
        await CalledAsync();
        return !FetchFails;
    }

    public async Task<bool> MergeMasterAsync(CancellationToken ct)
    {
        await CalledAsync();
        if (Conflicts)
        {
            events.Add("merge aborted");
            return false;
        }

        if (MasterAhead)
        {
            Head = Shas.Of(100 + ++merges);
            History.Add(Head);
            MasterAhead = false;
        }

        events.Add("merged master");
        return true;
    }

    public async Task<bool> MergesReviewedAsync(CancellationToken ct)
    {
        await CalledAsync();
        return !ReviewFails;
    }

    public async Task<string?> RemoteHeadAsync(string branch, CancellationToken ct)
    {
        await CalledAsync();
        return RemoteFails ? throw new GitException("git ls-remote failed: no origin") : Remote;
    }

    public async Task<bool> PushAsync(string branch, CancellationToken ct)
    {
        await CalledAsync();
        OnPush?.Invoke();
        ct.ThrowIfCancellationRequested();
        if (PushFails)
            return false;
        Remote = Head;
        events.Add($"push {Head}");
        return true;
    }

    public async Task<bool> MergesCleanlyAsync(string sha, CancellationToken ct)
    {
        await CalledAsync();
        return OldHeadMergesCleanly;
    }

    public async Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct)
    {
        await CalledAsync();
        return History.Contains(sha);
    }

    /// <summary>The files <see cref="ShowAsync"/> reads, by <c>revision:path</c>.</summary>
    public Dictionary<string, string> Files { get; } = [];

    public async Task<string?> ShowAsync(string revision, string path, CancellationToken ct)
    {
        await CalledAsync();
        return ShowFails
            ? throw new GitException($"git ls-tree failed: fatal: Not a valid object name {revision}")
            : Files.GetValueOrDefault($"{revision}:{path}");
    }

    public async Task<ReviewedChange> ChangeSinceAsync(string sha, CancellationToken ct)
    {
        await CalledAsync();
        if (ChangeUnlisted)
            throw new GitException("git rev-list failed: fatal: bad revision");
        return ResolvedMerges is { } resolved
            ? new ReviewedChange(
                [.. CommitsAfter.Select(line => line.Split(' ', 2)).Select(commit => new ListedCommit($"{commit[0]}-full", commit[0], commit[1]))],
                [.. resolved.Select(merge => new ListedCommit($"{merge}-full", merge, "Merge"))])
            : throw new MergeReviewException("scripts/merge-review.sh --resolved failed");
    }

    public async Task<string> TopLevelAsync(CancellationToken ct)
    {
        await CalledAsync();
        CleaningUp();
        return TopLevelFails ? throw new GitException("git rev-parse failed") : TopLevel;
    }

    public async Task<string> MainCheckoutAsync(CancellationToken ct)
    {
        await CalledAsync();
        return MainCheckoutFails ? throw new GitException("git worktree failed") : MainCheckout;
    }

    public async Task<bool> RemoveWorktreeAsync(string mainCheckout, string worktree, CancellationToken ct)
    {
        await CalledAsync();
        events.Add($"remove {worktree} from {mainCheckout}");
        WorktreeRemoved = !RemoveFails;
        return !RemoveFails;
    }

    public async Task<bool> DeleteBranchAsync(string mainCheckout, string branch, CancellationToken ct)
    {
        await CalledAsync();
        events.Add($"delete {branch} from {mainCheckout}");
        BranchDeleted = !DeleteFails;
        return !DeleteFails;
    }

    public async Task<bool> PruneAsync(string mainCheckout, CancellationToken ct)
    {
        await CalledAsync();
        events.Add($"prune from {mainCheckout}");
        return !PruneFails;
    }

    private async Task CalledAsync()
    {
        await Task.Yield();
        if (++calls > MaxCalls)
            throw new InvalidOperationException($"more than {MaxCalls} git calls: the run never ends");
    }
}

internal static class Shas
{
    public static string Head0 => Of(1);

    public static string Of(int n) => n.ToString("x40", System.Globalization.CultureInfo.InvariantCulture);
}
