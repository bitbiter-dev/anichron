namespace Anichron.Tools.Releasing;

/// <summary>The release under way: its record, and the issue that keeps it.</summary>
/// <param name="gitHub">Where the issue is.</param>
/// <param name="number">The issue.</param>
/// <param name="url">Its page.</param>
/// <param name="record">What it holds.</param>
internal sealed class ReleaseIssue(IReleaseGitHub gitHub, int number, string url, ReleaseRecord record)
{
    public ReleaseRecord Record { get; private set; } = record;

    public string Url => url;

    /// <summary>Keeps <paramref name="next"/>, in the issue first.</summary>
    /// <param name="next">The record with a new answer.</param>
    /// <param name="ct">A signal.</param>
    public async Task KeepAsync(ReleaseRecord next, CancellationToken ct)
    {
        await gitHub.EditRecordAsync(number, next.Render(), ct);
        Record = next;
    }

    /// <summary>Closes the issue, as completed or as not planned.</summary>
    /// <param name="completed">Whether the release came.</param>
    /// <param name="ct">A signal.</param>
    public Task CloseAsync(bool completed, CancellationToken ct) => gitHub.CloseRecordAsync(number, completed, ct);
}
