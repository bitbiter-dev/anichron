using System.Text.Json.Nodes;

namespace Anichron.Tools.HandsOn;

/// <summary>A finding of a run, with the answers it got when it was asked again.</summary>
/// <param name="Result">Its result in the run's report.</param>
/// <param name="Verified">
/// Its latest result in the reports that verify that one, but for a skip that holds nothing new; <c>null</c> without one.
/// </param>
/// <param name="IsAskedAgainSince">Whether a run on the device answered its check later.</param>
internal sealed record Finding(Result Result, Result? Verified, bool IsAskedAgainSince)
{
    /// <summary>What was found, in a line.</summary>
    public required string Line { get; init; }

    /// <summary>The build it was found on.</summary>
    public JsonNode? Build { get; init; }

    /// <summary>Its images' paths.</summary>
    public IReadOnlyList<string> Images { get; init; } = [];

    /// <summary>The <see cref="Result.Key"/> of an answer that verifies it.</summary>
    public string Key => Result.KeyOf(Result.Id, Result.AnsweredAt);

    public int? Issue => Verified?.Issue ?? Result.Issue;

    public string? Dropped => Verified?.Dropped ?? Result.Dropped;

    public bool IsFixed => Verified?.Answer == AnswerKinds.Ok;

    /// <summary>The findings of <paramref name="report"/>, in its order.</summary>
    /// <param name="report">A run's report.</param>
    /// <param name="device">Every report of its device.</param>
    public static IReadOnlyList<Finding> Of(RunReport report, IReadOnlyList<RunReport> device)
    {
        var verified = device.Where(other => other.Verifies == Path.GetFileName(report.Path))
            .SelectMany(other => other.Results)
            .OrderBy(result => result.AnsweredAt, StringComparer.Ordinal)
            .ToLookup(result => (result.Id, result.Verifies));
        var answered = device.Where(other => other.Verifies is null)
            .SelectMany(other => other.Results)
            .Where(result => (result.Answer != AnswerKinds.Skip || result.Issue is not null) && !Checks.IsAnythingElse(result.Id))
            .ToLookup(result => result.Id, result => result.AnsweredAt);
        return
        [
            .. report.Results.Where(result => result.IsFinding || result.Issue is not null).Select(result => new Finding(
                result,
                verified[(result.Id, result.AnsweredAt)].LastOrDefault(answer => TellsMore(answer, result)),
                answered[result.Id].Any(at => string.CompareOrdinal(at, result.AnsweredAt) > 0))
            {
                Line = report.LineOf(result) ?? result.Reason ?? $"answered {result.Answer}",
                Build = result.Json.ContainsKey("build") ? result.Build : report.Build,
                Images = [.. result.Images.Select(image => Path.Combine(report.Folder, image))],
            }),
        ];
    }

    private static bool TellsMore(Result answer, Result found)
        => answer.Answer != AnswerKinds.Skip || answer.Dropped is not null || (answer.Issue is not null && answer.Issue != found.Issue);
}

/// <summary>Whether a finding is asked again.</summary>
/// <param name="Finding">The finding.</param>
/// <param name="Issue">Its issue; <c>null</c> without one, or when GitHub could not be asked.</param>
/// <param name="NotAsked">Why it is not asked; <c>null</c> when it is.</param>
internal sealed record SortedFinding(Finding Finding, FindingIssue? Issue, string? NotAsked);

/// <summary>
/// Tells which findings are asked again on a build. By default those without an issue, and those whose issue is closed by
/// pull requests the build has. A dropped or fixed one never is, nor one whose check a run answered later, so that a fix
/// never clears a newer answer.
/// </summary>
/// <param name="gitHub">Tells what became of an issue.</param>
/// <param name="git">Tells what the build has.</param>
/// <param name="build">The testbed's build.</param>
internal sealed class FindingSorter(IHandsOnGitHub gitHub, IHandsOnGit git, JsonNode? build)
{
    private readonly Dictionary<int, FindingIssue?> issues = [];

    /// <summary>Sorts the findings, in their order.</summary>
    /// <param name="findings">The findings.</param>
    /// <param name="all">Whether one is asked whatever became of its issue.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">GitHub could not say what became of an issue, and not <paramref name="all"/> are asked.</exception>
    public async Task<IReadOnlyList<SortedFinding>> SortAsync(IReadOnlyList<Finding> findings, bool all, CancellationToken ct)
    {
        await git.FetchMasterAsync(ct);
        var sorted = new List<SortedFinding>();
        foreach (var finding in findings)
            sorted.Add(await SortAsync(finding, all, ct));
        return sorted;
    }

    private async Task<SortedFinding> SortAsync(Finding finding, bool all, CancellationToken ct)
    {
        if (Settled(finding) is { } settled)
            return new SortedFinding(finding, null, settled);
        if (finding.Issue is not { } number)
            return new SortedFinding(finding, null, null);
        var issue = await IssueAsync(number, all, ct);
        return new SortedFinding(finding, issue, all ? null : await UnfixedAsync(issue!, ct));
    }

    private static string? Settled(Finding finding) => finding switch
    {
        { Dropped: { } reason } => $"dropped: {reason}",
        { IsFixed: true } => "fixed",
        { IsAskedAgainSince: true } => "asked again since",
        _ => null,
    };

    private async Task<FindingIssue?> IssueAsync(int number, bool all, CancellationToken ct)
    {
        if (!issues.TryGetValue(number, out var issue))
        {
            issue = await ReadIssueAsync(number, all, ct);
            issues[number] = issue;
        }

        return issue;
    }

    private async Task<FindingIssue?> ReadIssueAsync(int number, bool all, CancellationToken ct)
    {
        try
        {
            return await gitHub.IssueAsync(number, ct);
        }
        catch (GitHubException e)
        {
            return all ? null : throw new ToolStopException($"{e.Message}\nverify --all asks every finding without its issue's state");
        }
    }

    private async Task<string?> UnfixedAsync(FindingIssue issue, CancellationToken ct) => issue switch
    {
        { State: FindingIssueState.Open } => $"#{issue.Number} is open",
        { State: FindingIssueState.NotPlanned } => $"#{issue.Number} is closed as not planned",
        { Fixes.Count: 0 } => $"#{issue.Number} was closed without a merged pull request",
        _ => await IsBuiltAsync(issue.Fixes, ct) ? null : $"#{issue.Number}'s fix is not in the build",
    };

    private async Task<bool> IsBuiltAsync(IReadOnlyList<string> fixes, CancellationToken ct)
    {
        foreach (var revision in TestbedBuild.Services.Select(service => TestbedBuild.RevisionOf(build, service.Key)))
        {
            foreach (var commit in fixes)
            {
                if (revision is null || !await git.HasCommitAsync(revision, commit, ct))
                    return false;
            }
        }

        return true;
    }
}
