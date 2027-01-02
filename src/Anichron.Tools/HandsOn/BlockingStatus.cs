using System.Globalization;
using System.Text;

namespace Anichron.Tools.HandsOn;

/// <summary>
/// How far the blocking checks are on each device, judged against a commit's checks. Its text is public: it holds check ids,
/// device names and counts, and nothing else of a report.
/// </summary>
/// <param name="Text">The status as Markdown.</param>
/// <param name="HasPassed">Whether every blocking check passed on every device that is asked it.</param>
internal sealed record BlockingStatus(string Text, bool HasPassed)
{
    private static IReadOnlyList<(CheckState State, string Name)> Groups
        => [(CheckState.Finding, "Open finding"), (CheckState.Outdated, "Outdated"), (CheckState.Unanswered, "Unanswered")];

    /// <summary>Reads the status.</summary>
    /// <param name="revision">The commit, or what names it.</param>
    /// <param name="reports">The reports.</param>
    /// <param name="archive">The checks of the commit and of each answer's build.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">git doesn't have the commit, or its checks can't be read.</exception>
    public static async Task<BlockingStatus> ReadAsync(string revision, ReportFolder reports, CheckArchive archive, CancellationToken ct)
    {
        var (commit, checklist, problem) = await archive.AtAsync(revision, ct) ?? throw new ToolStopException($"git has no commit {revision}");
        if (checklist is null)
            throw new ToolStopException($"cannot read the checks at {commit}: {problem}");
        var text = new StringBuilder($"**Blocking hands-on checks at {commit}**\n");
        var hasPassed = true;
        foreach (var device in checklist.Devices)
        {
            var history = await History.ReadAsync(reports.Of(device.Id), archive, ct);
            var checks = checklist.Checks.Where(check => check.IsBlockingOn(device.Id)).ToLookup(history.StateOf, check => $"`{check.Id}`");
            var total = checks.Sum(state => state.Count());
            var passed = checks[CheckState.Passed].Count();
            hasPassed &= passed == total;
            text.Append(CultureInfo.InvariantCulture, $"\n### {device.Name}\n\n{passed} of {total} passed.\n");
            var others = Groups.Where(state => checks.Contains(state.State))
                .Select(state => $"- **{state.Name}** ({checks[state.State].Count()}): {string.Join(", ", checks[state.State])}\n");
            text.Append(passed == total ? "" : $"\n{string.Concat(others)}");
        }

        return new BlockingStatus(text.ToString(), hasPassed);
    }
}
