namespace Anichron.Tools.ArchReview;

/// <summary>The review's issues and their milestones on GitHub.</summary>
internal interface IReviewTracker
{
    /// <summary>The issue as it is now.</summary>
    /// <param name="number">The issue.</param>
    /// <param name="ct">A signal.</param>
    Task<ReviewIssue> IssueAsync(int number, CancellationToken ct);

    /// <summary>The milestone's description as it is now, empty when it has none.</summary>
    /// <param name="milestone">The milestone's number.</param>
    /// <param name="ct">A signal.</param>
    Task<string> DescriptionAsync(int milestone, CancellationToken ct);

    /// <summary>Replaces the milestone's description.</summary>
    /// <param name="milestone">The milestone's number.</param>
    /// <param name="description">The new text.</param>
    /// <param name="ct">A signal.</param>
    Task DescribeAsync(int milestone, string description, CancellationToken ct);

    /// <summary>The numbers of the issues that block <paramref name="number"/>, closed ones included.</summary>
    /// <param name="number">The blocked issue.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<int>> BlockersAsync(int number, CancellationToken ct);

    /// <summary>Links <paramref name="blocker"/> as a blocker of <paramref name="number"/>.</summary>
    /// <param name="number">The blocked issue.</param>
    /// <param name="blocker">The blocking issue.</param>
    /// <param name="ct">A signal.</param>
    Task BlockAsync(int number, ReviewIssue blocker, CancellationToken ct);

    /// <summary>Closes the issue with a comment.</summary>
    /// <param name="number">The issue.</param>
    /// <param name="comment">The comment.</param>
    /// <param name="ct">A signal.</param>
    Task CloseAsync(int number, string comment, CancellationToken ct);
}

/// <summary>An issue.</summary>
/// <param name="Id">Its database id, which a blocker link takes.</param>
/// <param name="Number">Its number.</param>
/// <param name="State"><c>open</c> or <c>closed</c>.</param>
/// <param name="Labels">Its labels.</param>
/// <param name="Milestone">Its milestone, or <c>null</c>.</param>
internal sealed record ReviewIssue(long Id, int Number, string State, IReadOnlyList<string> Labels, ReviewMilestone? Milestone)
{
    /// <summary>Whether it is open.</summary>
    public bool IsOpen => State == "open";

    /// <summary>Its earliest release label, or <c>null</c>.</summary>
    public string? Release => Labels.Where(label => ReleaseKey.Of(label) is not null).MinBy(ReleaseKey.Of);

    /// <summary>Whether both have a release label and this one's release is the later.</summary>
    /// <param name="other">The other issue.</param>
    public bool IsForALaterReleaseThan(ReviewIssue other)
        => Release is { } mine && other.Release is { } theirs && Nullable.Compare(ReleaseKey.Of(mine), ReleaseKey.Of(theirs)) > 0;
}

/// <summary>An issue's milestone.</summary>
/// <param name="Number">Its number.</param>
/// <param name="Title">Its title.</param>
internal sealed record ReviewMilestone(int Number, string Title);
