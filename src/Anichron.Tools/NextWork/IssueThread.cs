using System.Text.RegularExpressions;

namespace Anichron.Tools.NextWork;

/// <summary>What the owner's comments on an issue settle about it.</summary>
internal static partial class IssueThread
{
    public static DesignNote? Note(IReadOnlyList<IssueComment> comments)
        => Latest(comments, "Design note") is { } note
            ? new DesignNote(
                Answered(comments, note, IsApproval),
                Answered(comments, note, body => HasHeading(body, "Decision")))
            : null;

    public static bool OpenObjection(IReadOnlyList<IssueComment> comments)
        => Latest(comments, "Objection") is { } objection
            && !Answered(comments, objection, body => IsApproval(body) || HasHeading(body, "Decision"));

    public static bool OpenQuestions(IReadOnlyList<IssueComment> comments)
        => Latest(comments, "Open questions") is { } questions
            && !Answered(comments, questions, body => HasHeading(body, "Decision"));

    private static IssueComment? Latest(IReadOnlyList<IssueComment> comments, string heading)
        => comments.LastOrDefault(comment => HasHeading(comment.Body, heading));

    private static bool Answered(IReadOnlyList<IssueComment> comments, IssueComment after, Func<string, bool> answer)
        => comments.Any(comment => comment.CreatedAt > after.CreatedAt && answer(comment.Body));

    private static bool HasHeading(string body, string name)
        => Regex.IsMatch(body, $@"^##\s+{Regex.Escape(name)}\b", RegexOptions.Multiline, TimeSpan.FromSeconds(1));

    private static bool IsApproval(string body) => Approval().IsMatch(body);

    [GeneratedRegex(@"\A[\s*]*Design approved", RegexOptions.IgnoreCase)]
    private static partial Regex Approval();
}

internal sealed record DesignNote(bool ApprovedAfter, bool DecidedAfter);
