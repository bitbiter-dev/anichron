using Anichron.Tools.Land;

namespace Anichron.Tools.Tests.Unit.Land;

/// <summary>
/// A worktree whose branch <c>feature</c> is at <see cref="Head"/>, pushed at <see cref="Remote"/>, with
/// origin/master ahead of it until merged in.
/// </summary>
/// <param name="events">Where what changed is recorded, beside GitHub's calls.</param>
internal sealed class FakeGit(List<string> events) : IGit
{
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

    public bool RemoteFails { get; set; }

    public bool HeadFails { get; set; }

    public bool OldHeadMergesCleanly { get; set; } = true;

    public HashSet<string> History { get; } = [Shas.Head0];

    public List<string> CommitsAfter { get; } = [];

    public List<string>? ResolvedMerges { get; set; } = [];

    public string TopLevel { get; set; } = "/repo/.claude/worktrees/feature";

    public string MainCheckout { get; set; } = "/repo";

    public bool TopLevelFails { get; set; }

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

    public Task<string?> BranchAsync() => Task.FromResult(Branch);

    public Task<bool> IsCleanAsync() => Task.FromResult(Clean);

    public Task<string> HeadAsync()
        => HeadFails ? throw new GitException("git rev-parse failed: broken") : Task.FromResult(Head);

    public Task<bool> FetchMasterAsync() => Task.FromResult(!FetchFails);

    public Task<bool> MergeMasterAsync()
    {
        if (Conflicts)
        {
            events.Add("merge aborted");
            return Task.FromResult(false);
        }

        if (MasterAhead)
        {
            Head = Shas.Of(100 + ++merges);
            History.Add(Head);
            MasterAhead = false;
        }

        events.Add("merged master");
        return Task.FromResult(true);
    }

    public Task<bool> MergesReviewedAsync() => Task.FromResult(!ReviewFails);

    public Task<string?> RemoteHeadAsync(string branch)
        => RemoteFails ? throw new GitException("git ls-remote failed: no origin") : Task.FromResult(Remote);

    public Task<bool> PushAsync(string branch)
    {
        if (PushFails)
            return Task.FromResult(false);
        Remote = Head;
        events.Add($"push {Head}");
        return Task.FromResult(true);
    }

    public Task<bool> MergesCleanlyAsync(string sha) => Task.FromResult(OldHeadMergesCleanly);

    public Task<bool> IsAncestorOfHeadAsync(string sha) => Task.FromResult(History.Contains(sha));

    public Task<IReadOnlyList<string>> CommitsAfterAsync(string sha) => Task.FromResult<IReadOnlyList<string>>(CommitsAfter);

    public Task<IReadOnlyList<string>> ResolvedMergesAsync(string sha)
        => ResolvedMerges is null
            ? throw new GitException("scripts/merge-review.sh --resolved failed")
            : Task.FromResult<IReadOnlyList<string>>(ResolvedMerges);

    public Task<string> TopLevelAsync()
        => TopLevelFails ? throw new GitException("git rev-parse failed") : Task.FromResult(TopLevel);

    public Task<string> MainCheckoutAsync()
        => MainCheckoutFails ? throw new GitException("git worktree failed") : Task.FromResult(MainCheckout);

    public Task<bool> RemoveWorktreeAsync(string mainCheckout, string worktree)
    {
        events.Add($"remove {worktree} from {mainCheckout}");
        WorktreeRemoved = !RemoveFails;
        return Task.FromResult(!RemoveFails);
    }

    public Task<bool> DeleteBranchAsync(string mainCheckout, string branch)
    {
        events.Add($"delete {branch} from {mainCheckout}");
        BranchDeleted = !DeleteFails;
        return Task.FromResult(!DeleteFails);
    }

    public Task<bool> PruneAsync(string mainCheckout)
    {
        events.Add($"prune from {mainCheckout}");
        return Task.FromResult(!PruneFails);
    }
}

internal static class Shas
{
    public static string Head0 => Of(1);

    public static string Of(int n) => n.ToString("x40", System.Globalization.CultureInfo.InvariantCulture);
}
