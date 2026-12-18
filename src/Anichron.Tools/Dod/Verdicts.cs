using System.Text.RegularExpressions;

namespace Anichron.Tools.Dod;

/// <summary>What <c>## Ruling</c> and <c>## Look</c> comments make of a PR's <c>## Done</c> rows.</summary>
internal static partial class Verdicts
{
    public const string LookRow = "look-confirmed";

    /// <summary>The rows each <c>## Ruling</c> comment names, with its link; a later ruling wins.</summary>
    /// <param name="comments">The PR's comments, oldest first.</param>
    public static Dictionary<string, string> Rulings(IReadOnlyList<Comment> comments)
    {
        var rulings = new Dictionary<string, string>();
        foreach (var comment in comments)
        {
            var lines = comment.Body.Replace("\r", "", StringComparison.Ordinal).Split('\n');
            var heading = Array.FindIndex(lines, line => line.TrimEnd() == "## Ruling");
            if (heading < 0)
                continue;
            var header = Array.FindIndex(lines, heading, line => line.StartsWith("| Row |", StringComparison.Ordinal));
            if (header < 0)
                continue;
            foreach (var line in lines.Skip(header + 2).TakeWhile(line => line.StartsWith('|')))
                rulings[Markdown.Cells(line)[1]] = comment.Url;
        }

        return rulings;
    }

    /// <summary>Every listed row a ruling names, not yet DONE, marked DONE with the ruling's link.</summary>
    /// <param name="rows">The block's rows.</param>
    /// <param name="rulings">The rulings.</param>
    public static List<DoneRow> Ruled(IReadOnlyList<DoneRow> rows, Dictionary<string, string> rulings)
        => [.. rows.Select(row => !row.IsDone && rulings.TryGetValue(row.Id, out var url) ? row with { Verdict = DoneRow.Done, Evidence = url } : row)];

    /// <summary>The latest <c>## Look</c> comment and its <c>Shown at</c> sha, or <c>null</c>.</summary>
    /// <param name="comments">The PR's comments, oldest first.</param>
    public static (Comment Comment, string Shown)? Look(IReadOnlyList<Comment> comments)
    {
        foreach (var comment in comments.Reverse())
        {
            var body = comment.Body.Replace("\r", "", StringComparison.Ordinal);
            if (!body.Split('\n').Any(line => line.TrimEnd() == "## Look"))
                continue;
            var shown = ShownAt().Match(body);
            return shown.Success ? (comment, shown.Groups[1].Value) : null;
        }

        return null;
    }

    /// <summary>
    /// The <c>look-confirmed</c> row as the latest look decides it: DONE citing the look while its <c>Shown at</c> is
    /// an ancestor of HEAD and nothing since changes a path the row's trigger names; otherwise MISSING, citing why.
    /// </summary>
    /// <param name="rows">The block's rows.</param>
    /// <param name="comments">The PR's comments, oldest first.</param>
    /// <param name="looks">Whether a changed path is one <c>look-confirmed</c>'s trigger names.</param>
    /// <param name="git">The worktree.</param>
    /// <param name="ct">A signal.</param>
    public static async Task<List<DoneRow>> LookedAsync(
        IReadOnlyList<DoneRow> rows, IReadOnlyList<Comment> comments, Func<string, bool> looks, IDodGit git, CancellationToken ct)
    {
        if (!rows.Any(row => row.Id == LookRow) || Look(comments) is not var (look, shown))
            return [.. rows];

        var missing = await WhyMissingAsync();
        var verdict = missing is null ? DoneRow.Done : DoneRow.Missing;
        var evidence = missing ?? $"{look.Url} (Shown at {shown})";
        return [.. rows.Select(row => row.Id == LookRow ? row with { Verdict = verdict, Evidence = evidence } : row)];

        async Task<string?> WhyMissingAsync()
        {
            if (!await git.IsAncestorOfHeadAsync(shown, ct))
                return $"the look's Shown at {shown} is not an ancestor of HEAD";
            foreach (var change in await git.ChangesAfterAsync(shown, ct))
            {
                if (FileDiff.Parse(change.Diff).FirstOrDefault(file => looks(file.Path)) is { } file)
                    return $"{change.Commit} changes {file.Path} after the look's Shown at {shown}";
            }

            return null;
        }
    }

    [GeneratedRegex(@"Shown at ([0-9a-f]{7,40})\b")]
    private static partial Regex ShownAt();
}
