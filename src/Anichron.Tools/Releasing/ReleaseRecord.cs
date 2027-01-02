using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Releasing;

/// <summary>The open gate issues a release came in spite of.</summary>
/// <param name="Open">The issues.</param>
/// <param name="Reason">Why it came anyway.</param>
internal sealed record GateOverride(IReadOnlyList<GateIssue> Open, string Reason);

/// <summary>The floor simulator's answers a release came in spite of.</summary>
/// <param name="Report">What its reports say of the commit; <c>null</c> without one.</param>
/// <param name="Reason">Why it came anyway.</param>
internal sealed record FloorOverride(FloorReport? Report, string Reason);

/// <summary>That the testbed's scenarios passed on the images.</summary>
/// <param name="At">When.</param>
/// <param name="Digests">The <see cref="PublishedImages.Digests"/> they ran on.</param>
internal sealed record ScenarioPass(DateTimeOffset At, string Digests);

/// <summary>How the maintainer's look at the images went.</summary>
/// <param name="At">When.</param>
/// <param name="Problem">What was wrong, or <c>null</c> when it passed.</param>
/// <param name="Digests">The <see cref="PublishedImages.Digests"/> looked at.</param>
internal sealed record StackResult(DateTimeOffset At, string? Problem, string Digests);

/// <summary>The maintainer's answer on what an upgrade needs.</summary>
/// <param name="Text">The note, or <c>null</c> when none is needed.</param>
internal sealed record UpgradeNote(string? Text);

/// <summary>
/// One release's answers. Its issue's text holds them twice: for people, and as JSON in an HTML comment, which is what a
/// restart reads.
/// </summary>
/// <param name="Tag">The release's tag.</param>
/// <param name="Commit">The full sha it tags.</param>
/// <param name="Subject">That commit's subject.</param>
internal sealed partial record ReleaseRecord(string Tag, string Commit, string Subject)
{
    private const string opening = "<!-- release-record\n";
    private const string closing = "\n-->\n";

    /// <summary>When the checks that can't be overridden last passed.</summary>
    public DateTimeOffset? Checked { get; init; }

    public GateOverride? Gate { get; init; }

    /// <summary>Whether the maintainer said that every beta kept the data promise and no data-loss or privacy bug is open.</summary>
    public bool PromiseKept { get; init; }

    public FloorOverride? Floor { get; init; }

    public ScenarioPass? Scenarios { get; init; }

    public StackResult? Stack { get; init; }

    public UpgradeNote? Note { get; init; }

    /// <summary>The release workflow's run that an earlier, deleted tag of that name left.</summary>
    public long? EarlierRun { get; init; }

    private static JsonSerializerOptions Format => new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    /// <summary>The version of <see cref="Tag"/>.</summary>
    /// <exception cref="ToolStopException">It is no release's tag.</exception>
    public ReleaseVersion Version() => ReleaseVersion.Parse(Tag) ?? throw new ToolStopException($"{Tag} is no release tag");

    /// <summary>The commit as the maintainer reads it.</summary>
    public string CommitLabel() => $"{Commit[..8]} {Title(Subject)}";

    /// <summary>A commit's subject without the issue and pull request numbers at its end.</summary>
    /// <param name="subject">The subject.</param>
    public static string Title(string subject) => Numbers().Replace(subject, "");

    /// <summary>Reads the record in an issue's text, or <c>null</c> when it holds none that can be read.</summary>
    /// <param name="body">The text.</param>
    public static ReleaseRecord? Parse(string body)
    {
        var text = body.ReplaceLineEndings("\n");
        if (!text.StartsWith(opening, StringComparison.Ordinal) || text[opening.Length..].Split(closing, 2) is not [var json, _])
            return null;
        try
        {
            var record = JsonSerializer.Deserialize<ReleaseRecord>(json, Format);
            return record is not null && ReleaseVersion.Parse(record.Tag) is not null && Sha().IsMatch(record.Commit) ? record : null;
        }
        // Stryker disable once Block
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The issue's text.</summary>
    public string Render()
    {
        var text = new StringBuilder(opening + JsonSerializer.Serialize(this, Format) + closing);
        text.Append("\n`scripts/release-wizard.sh` writes this issue and reads it to go on with an interrupted release. Close it to give the release up.\n\n");
        text.Append(CultureInfo.InvariantCulture, $"- **Commit:** {Commit} {Subject}\n");
        text.Append(CultureInfo.InvariantCulture, $"- **On master, `CI gate` passed, images published, version free:** {(Checked is { } at ? Time(at) : "not yet")}\n");
        if (Version().GateLabel is { } label)
            text.Append(CultureInfo.InvariantCulture, $"- **No open `{label}` issue:** {GateText()}\n");
        if (Version().IsFirstStable)
            text.Append(CultureInfo.InvariantCulture, $"- **Every beta kept the data promise, and no data-loss or privacy bug is open:** {(PromiseKept ? "yes" : "not yet")}\n");
        text.Append(CultureInfo.InvariantCulture, $"- **Floor simulator:** {FloorText()}\n");
        text.Append(CultureInfo.InvariantCulture, $"- **Testbed scenarios:** {(Scenarios is { } pass ? $"passed, {Time(pass.At)}" : "not yet")}\n");
        text.Append(CultureInfo.InvariantCulture, $"- **Stack check:** {StackText()}\n");
        text.Append(CultureInfo.InvariantCulture, $"- **Upgrade note:** {NoteText()}\n");
        return text.ToString();
    }

    private string GateText()
        => Gate is null
            ? Unless("none was open")
            : $"released anyway: {Gate.Reason}{string.Concat(Gate.Open.Select(issue => $"\n  - #{issue.Number} {issue.Title}"))}";

    private string FloorText()
        => Floor is null
            ? Unless("every blocking check passed")
            : $"{Describe(Floor.Report)}; released anyway: {Floor.Reason}";

    private string StackText() => Stack switch
    {
        null => "not yet",
        { Problem: null } => $"passed, {Time(Stack.At)}",
        _ => $"failed, {Time(Stack.At)}: {Stack.Problem}",
    };

    private string NoteText() => Note switch
    {
        null => "not yet",
        { Text: null } => "none needed",
        _ => $"\n\n{Note.Text}",
    };

    private string Unless(string passed) => Checked is null ? "not yet" : passed;

    /// <summary>What the floor simulator's reports say of a commit, in a line.</summary>
    /// <param name="report">The reports' answer; <c>null</c> without one.</param>
    public static string Describe(FloorReport? report)
    {
        if (report is null)
            return "no finished report on this commit";
        string[] parts =
        [
            .. report.Findings.Count > 0 ? [$"a finding in {string.Join(", ", report.Findings)}"] : Array.Empty<string>(),
            .. report.Unanswered.Count > 0 ? [$"no answer to {string.Join(", ", report.Unanswered)}"] : Array.Empty<string>(),
        ];
        return string.Join("; ", parts);
    }

    private static string Time(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"( \(#[0-9]+(, #[0-9]+)*\))+\z")]
    private static partial Regex Numbers();

    [GeneratedRegex(@"\A[0-9a-f]{40}\z")]
    private static partial Regex Sha();
}
