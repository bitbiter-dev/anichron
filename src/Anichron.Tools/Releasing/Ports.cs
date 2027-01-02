namespace Anichron.Tools.Releasing;

/// <summary>An open issue with the <c>release-record</c> label.</summary>
/// <param name="Number">Its number.</param>
/// <param name="Url">Its page.</param>
/// <param name="Body">Its text, a <see cref="ReleaseRecord"/>'s.</param>
internal sealed record RecordIssue(int Number, string Url, string Body);

/// <summary>An open issue.</summary>
/// <param name="Number">Its number.</param>
/// <param name="Title">Its title.</param>
internal sealed record GateIssue(int Number, string Title);

/// <summary>A GitHub release.</summary>
/// <param name="IsDraft">Whether it is still to be published.</param>
/// <param name="Body">Its notes.</param>
/// <param name="Url">Its page.</param>
internal sealed record ReleaseView(bool IsDraft, string Body, string Url);

/// <summary>A run of the release workflow.</summary>
/// <param name="DatabaseId">Its id.</param>
/// <param name="Status">Such as <c>completed</c>.</param>
/// <param name="Conclusion">Such as <c>success</c>; empty while it runs.</param>
/// <param name="Url">Its page.</param>
internal sealed record ReleaseRun(long DatabaseId, string Status, string Conclusion, string Url);

/// <summary>A commit's <c>CI gate</c> check.</summary>
/// <param name="Status">Such as <c>completed</c>.</param>
/// <param name="Conclusion">Such as <c>success</c>; <c>null</c> while it runs.</param>
/// <param name="StartedAt">When it started.</param>
internal sealed record GateCheck(string Status, string? Conclusion, DateTimeOffset? StartedAt);

/// <summary>What <c>scripts/release-images.sh</c> says of a commit's images.</summary>
/// <param name="Images">The images, or <c>null</c> when they can't be released.</param>
/// <param name="Problem">Why not.</param>
internal sealed record ImagesAnswer(PublishedImages? Images, string Problem);

/// <summary>A commit's published images.</summary>
/// <param name="Tag">Their <c>sha-</c> tag.</param>
/// <param name="Digests">Each image's repository and digest, which stay equal only while the tag isn't overwritten.</param>
internal sealed record PublishedImages(string Tag, string Digests);

/// <summary>What <c>scripts/hands-on.sh floor</c> says of a commit; it passed when both lists are empty.</summary>
/// <param name="Commit">The commit.</param>
/// <param name="Findings">The blocking checks whose latest answer is a finding.</param>
/// <param name="Unanswered">The blocking checks without an answer.</param>
internal sealed record FloorReport(string Commit, IReadOnlyList<string> Findings, IReadOnlyList<string> Unanswered)
{
    public bool Passed => Findings.Count + Unanswered.Count == 0;
}

/// <summary>The release's GitHub repository.</summary>
internal interface IReleaseGitHub
{
    Task<IReadOnlyList<TagRuleset>> RulesetsAsync(CancellationToken ct);

    Task<IReadOnlyList<RecordIssue>> OpenRecordsAsync(CancellationToken ct);

    /// <summary>Opens a release's issue.</summary>
    /// <param name="title">Its title.</param>
    /// <param name="body">Its text.</param>
    /// <param name="ct">A signal.</param>
    Task<RecordIssue> OpenRecordAsync(string title, string body, CancellationToken ct);

    Task EditRecordAsync(int number, string body, CancellationToken ct);

    /// <summary>Closes a release's issue, as completed or as not planned.</summary>
    /// <param name="number">The issue.</param>
    /// <param name="completed">Whether the release came.</param>
    /// <param name="ct">A signal.</param>
    Task CloseRecordAsync(int number, bool completed, CancellationToken ct);

    /// <summary>A commit's newest <c>CI gate</c> check, or <c>null</c>.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="ct">A signal.</param>
    Task<GateCheck?> GateAsync(string commit, CancellationToken ct);

    Task<IReadOnlyList<GateIssue>> OpenIssuesAsync(string label, CancellationToken ct);

    /// <summary>The release of a tag, drafts included, or <c>null</c>.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="ct">A signal.</param>
    Task<ReleaseView?> ReleaseAsync(string tag, CancellationToken ct);

    /// <summary>The tag of the newest published release, or <c>null</c>.</summary>
    /// <param name="ct">A signal.</param>
    Task<string?> NewestPublishedAsync(CancellationToken ct);

    /// <summary>The release workflow's newest run for a tag, or <c>null</c>.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="ct">A signal.</param>
    Task<ReleaseRun?> RunAsync(string tag, CancellationToken ct);

    /// <summary>What the failed steps of a run printed.</summary>
    /// <param name="id">The run.</param>
    /// <param name="ct">A signal.</param>
    Task<string> FailedLogAsync(long id, CancellationToken ct);

    /// <summary>Publishes a draft with these notes, in one call.</summary>
    /// <param name="tag">Its tag.</param>
    /// <param name="notes">All its notes.</param>
    /// <param name="ct">A signal.</param>
    Task PublishAsync(string tag, string notes, CancellationToken ct);
}

/// <summary>The checkout, and origin's master and tags.</summary>
internal interface IReleaseGit
{
    Task<bool> FetchMasterAsync(CancellationToken ct);

    /// <summary>origin's <c>v*</c> tags, each with the commit it tags.</summary>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyDictionary<string, string>> TagsAsync(CancellationToken ct);

    /// <summary>origin/master's last commits, newest first.</summary>
    /// <param name="count">At most how many.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<ListedCommit>> MasterCommitsAsync(int count, CancellationToken ct);

    Task<bool> IsOnMasterAsync(string commit, CancellationToken ct);

    /// <summary>A commit's <c>.github/release-signers</c>, which its release workflow goes by, or <c>null</c> without one.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="ct">A signal.</param>
    Task<string?> SignersAsync(string commit, CancellationToken ct);

    /// <summary>What a self-hoster configures, as it changed since a release: a diff, empty when it didn't.</summary>
    /// <param name="tag">The release's tag.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="ct">A signal.</param>
    Task<string> ConfigurationChangesAsync(string tag, string commit, CancellationToken ct);

    Task<bool> SignTagAsync(string tag, string commit, SigningKey key, CancellationToken ct);

    /// <summary>Deletes the checkout's own tag, not origin's.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> DeleteTagAsync(string tag, CancellationToken ct);

    Task<bool> PushTagAsync(string tag, CancellationToken ct);
}

/// <summary>The repository's scripts the wizard runs; each script's header says what it does.</summary>
internal interface IReleaseScripts
{
    /// <summary><c>release-images.sh</c>.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="version">The version that must be free, or <c>null</c>.</param>
    /// <param name="ct">A signal.</param>
    Task<ImagesAnswer> ImagesAsync(string commit, string? version, CancellationToken ct);

    /// <summary><c>hands-on.sh floor</c>.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">It failed.</exception>
    Task<IReadOnlyList<FloorReport>> FloorAsync(CancellationToken ct);

    /// <summary><c>hands-on.sh status</c>: what is open of the blocking checks on any device, or <c>null</c> when all passed.</summary>
    /// <param name="commit">The commit whose checks count.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">It failed.</exception>
    Task<string?> OpenChecksAsync(string commit, CancellationToken ct);

    /// <summary><c>testbed.sh check</c>, its output shown as it comes; whether every scenario left what it declares.</summary>
    /// <param name="images">The images it runs on.</param>
    /// <param name="ct">A signal; the script then removes what it made.</param>
    Task<bool> CheckScenariosAsync(PublishedImages images, CancellationToken ct);

    /// <summary><c>release-stack.sh start</c>, its output shown as it comes; whether the stack is up.</summary>
    /// <param name="imageTag">The images' tag.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> StartStackAsync(string imageTag, CancellationToken ct);

    /// <summary><c>release-stack.sh stop</c>, its output shown; whether the stack is gone.</summary>
    /// <param name="ct">A signal.</param>
    Task<bool> StopStackAsync(CancellationToken ct);

    /// <summary><c>release-signature.sh</c>, its output shown; whether the checkout's tag is signed as the workflow asks.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> IsSignedAsync(string tag, CancellationToken ct);
}
