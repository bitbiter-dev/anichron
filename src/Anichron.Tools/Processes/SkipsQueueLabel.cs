using System.ComponentModel;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Processes;

/// <summary>What a run learned about its label.</summary>
/// <param name="Labelled">Whether it has it.</param>
/// <param name="Answered">Whether GitHub answered, or did not have to be asked.</param>
/// <param name="Says">What a waiting run says about it, when that differs from what it said last.</param>
/// <param name="Reason">Said after it.</param>
internal sealed record LabelReading(bool Labelled, bool Answered, string Says, string Reason = "")
{
    /// <summary>No issue or PR of the run has the label; also what a run counts as before it asks.</summary>
    public static LabelReading Ordinary => new(false, true, $"counts as ordinary work: no issue or PR of it has the label {SkipsQueueLabel.Name}");

    /// <summary>The time until the label is read again.</summary>
    /// <param name="unanswered">That time after a read that got no answer.</param>
    public TimeSpan NextAfter(TimeSpan unanswered) => Answered ? TimeSpan.FromSeconds(60) : unanswered;

    /// <summary>The run has neither an issue nor a PR.</summary>
    public static LabelReading Nameless => new(false, true, "counts as ordinary work: its branch has no open PR and names no issue");

    public static LabelReading By(string labelled) => new(true, true, $"goes first: {labelled} has the label {SkipsQueueLabel.Name}");

    public static LabelReading Unread(string reason)
        => new(false, false, $"counts as ordinary work: its label {SkipsQueueLabel.Name} could not be read", $": {reason}");
}

/// <summary>
/// Reads whether the work on the checked-out branch goes ahead of the queue: the branch's open PR, an open issue that PR
/// closes, or the open issue whose number the branch's name starts with, after an optional <c>&lt;type&gt;/</c>, has
/// the label. A fork's PR does not count.
/// </summary>
/// <param name="git">The checkout.</param>
/// <param name="gh">Asks GitHub, in one call.</param>
/// <param name="clock">Times the call.</param>
internal sealed partial class SkipsQueueLabel(GitCli git, GhCli gh, TimeProvider clock)
{
    public const string Name = "skips-queue";

    private const string query =
        "query($owner: String!, $repo: String!, $branch: String!, $label: String!) { repository(owner: $owner, name: $repo) { "
        + "issues(states: OPEN, labels: [$label], first: 100) { nodes { number } } "
        + "pullRequests(states: OPEN, headRefName: $branch, first: 100) { nodes { number isCrossRepository "
        + "labels(first: 100) { nodes { name } } closingIssuesReferences(first: 100) { nodes { number } } } } } }";

    private static TimeSpan Limit => TimeSpan.FromSeconds(10);

    /// <summary>Reads it. Only <paramref name="ct"/> makes it throw.</summary>
    /// <param name="ct">A signal.</param>
    public async Task<LabelReading> ReadAsync(CancellationToken ct)
    {
        using var limit = new CancellationTokenSource(Limit, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, limit.Token);
        try
        {
            if (await git.BranchAsync(either.Token) is not { } branch)
                return LabelReading.Nameless;
            var answer = await gh.JsonAsync<Answer>(
                ["api", "graphql", "-F", "owner={owner}", "-F", "repo={repo}", "-f", $"branch={branch}", "-f", $"label={Name}", "-f", $"query={query}"],
                GhCli.CamelCase,
                either.Token);
            return Read(branch, answer.Data.Repository);
        }
        catch (Exception e) when (e is ToolStopException or Win32Exception)
        {
            return LabelReading.Unread(e.Message);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return LabelReading.Unread($"no answer within {Limit.TotalSeconds:0} seconds");
        }
    }

    private static LabelReading Read(string branch, Repository repository)
    {
        var labelled = repository.Issues.Nodes.Select(issue => GhCli.Argument(issue.Number)).ToHashSet();
        var pullRequests = repository.PullRequests.Nodes.Where(pr => !pr.IsCrossRepository).ToList();
        var named = LeadingNumber().Match(branch).Groups[1].Value;
        var issues = pullRequests.SelectMany(pr => pr.ClosingIssuesReferences.Nodes).Select(issue => GhCli.Argument(issue.Number)).Append(named);
        var by = pullRequests.Where(pr => pr.Labels.Nodes.Contains(new LabelNode(Name))).Select(pr => $"PR #{GhCli.Argument(pr.Number)}")
            .Concat(issues.Where(labelled.Contains).Select(issue => $"issue #{issue}"))
            .FirstOrDefault();
        if (by is not null)
            return LabelReading.By(by);
        return pullRequests.Count == 0 && named.Length == 0 ? LabelReading.Nameless : LabelReading.Ordinary;
    }

    [GeneratedRegex(@"^(?:[^/]+/)?(\d+)")]
    private static partial Regex LeadingNumber();

    private sealed record Answer(Data Data);

    private sealed record Data(Repository Repository);

    private sealed record Repository(Connection<Issue> Issues, Connection<PullRequest> PullRequests);

    private sealed record Connection<T>(List<T> Nodes);

    private sealed record Issue(int Number);

    private sealed record LabelNode([property: JsonPropertyName("name")] string Label);

    private sealed record PullRequest(int Number, bool IsCrossRepository, Connection<LabelNode> Labels, Connection<Issue> ClosingIssuesReferences);
}
