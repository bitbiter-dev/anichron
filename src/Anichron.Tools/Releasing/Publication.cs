using Anichron.Tools.Terminal;
using System.Text;

namespace Anichron.Tools.Releasing;

/// <summary>From the pushed tag to the published release.</summary>
/// <param name="prompts">What it asks.</param>
/// <param name="seams">What it reads and publishes.</param>
internal sealed class Publication(Prompts prompts, ReleaseSeams seams)
{
    private const int logLines = 20;

    /// <summary>How long after its start the workflow's draft is waited for.</summary>
    public static TimeSpan Timeout => TimeSpan.FromMinutes(60);

    /// <summary>The time between two looks.</summary>
    public static TimeSpan Poll => TimeSpan.FromSeconds(10);

    /// <summary>The tag's release, once the release workflow has opened it.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="earlier">A run of the workflow from before the tag was pushed, which counts for nothing.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The workflow failed, or took too long.</exception>
    public async Task<ReleaseView> ReleaseAsync(string tag, long? earlier, CancellationToken ct)
    {
        var deadline = seams.Clock.GetUtcNow() + Timeout;
        var waiting = false;
        while (true)
        {
            if (await LookAsync(tag, earlier, ct) is { } release)
                return release;
            if (seams.Clock.GetUtcNow() >= deadline)
                throw new ToolStopException($"no draft of {tag} yet: look at the Release workflow on GitHub, then run this again");
            if (!waiting)
                await prompts.SayAsync("Waiting for the release workflow, which takes minutes.\n");
            waiting = true;
            await Task.Delay(Poll, seams.Clock, ct);
        }
    }

    /// <summary>Asks for the upgrade note, unless the record has it, and publishes the draft.</summary>
    /// <param name="release">The release, which keeps the note.</param>
    /// <param name="draft">Its draft.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="QuitException">The maintainer stopped; nothing was published.</exception>
    public async Task PublishAsync(ReleaseIssue release, ReleaseView draft, CancellationToken ct)
    {
        if (release.Record.Note is null)
        {
            await ShowConfigurationAsync(release.Record, ct);
            await AskNoteAsync(release, ct);
        }

        while (true)
        {
            var top = Top(release.Record);
            await prompts.SayAsync(top.Length == 0 ? "The notes stay as GitHub generated them.\n" : $"Above the generated notes:\n\n{top}");
            if ((await prompts.ChooseAsync([Choice.Enter($"publish {release.Record.Tag}"), new Choice('e', "answer again"), Choice.Stop], ct)).IsEnter)
                break;
            await AskNoteAsync(release, ct);
        }

        await seams.GitHub.PublishAsync(release.Record.Tag, Top(release.Record) + draft.Body, ct);
        await prompts.SayAsync($"Published {release.Record.Tag}: {draft.Url}\n");
    }

    private static string Top(ReleaseRecord record)
        => (record.Version().IsAlpha ? "A dry run of the release path, not for use. Run `edge` until v1.0.0-beta.1.\n\n" : "")
            + (record.Note?.Text is { } note ? $"## Upgrade note\n\n{note}\n\n" : "");

    private async Task<ReleaseView?> LookAsync(string tag, long? earlier, CancellationToken ct)
    {
        try
        {
            if (await seams.GitHub.ReleaseAsync(tag, ct) is { } release)
                return release;
            if (await seams.GitHub.RunAsync(tag, ct) is not { Status: "completed" } run || run.DatabaseId == earlier)
                return null;
            if (run.Conclusion == "success")
                return await seams.GitHub.ReleaseAsync(tag, ct) ?? throw new ToolStopException($"the release workflow opened no draft of {tag}: {run.Url}");
            var log = (await seams.GitHub.FailedLogAsync(run.DatabaseId, ct)).TrimEnd().Split('\n');
            await prompts.SayAsync($"{string.Join('\n', log.TakeLast(logLines))}\n");
            throw new ToolStopException($"the release workflow failed (above); docs/releasing.md says what to do: {run.Url}");
        }
        catch (GitHubException e) when (e.Unreachable)
        {
            return null;
        }
    }

    private async Task ShowConfigurationAsync(ReleaseRecord record, CancellationToken ct)
    {
        if (await seams.GitHub.NewestPublishedAsync(ct) is not { } previous)
        {
            await prompts.SayAsync("This is the first release, so there is nothing to upgrade from.\n");
            return;
        }

        var changes = await seams.Git.ConfigurationChangesAsync(previous, record.Commit, ct);
        await prompts.SayAsync(changes.Length == 0
            ? $"What a self-hoster configures hasn't changed since {previous}.\n"
            : $"What a self-hoster configures, as it changed since {previous}:\n\n{changes}\n");
    }

    private async Task AskNoteAsync(ReleaseIssue release, CancellationToken ct)
    {
        var answer = await prompts.ChooseAsync(
            "Does an upgrade need an upgrade note (ADR 0022)? ", [new Choice('w', "write it"), new Choice('n', "none needed"), Choice.Stop], ct);
        var note = new UpgradeNote(answer.Key == 'w' ? await LinesAsync(ct) : null);
        await release.KeepAsync(release.Record with { Note = note }, ct);
    }

    private async Task<string> LinesAsync(CancellationToken ct)
    {
        await prompts.SayAsync("The note, in Markdown; a line with only a full stop ends it.\n");
        while (true)
        {
            var note = new StringBuilder();
            while (await prompts.AskAsync(">", ct) is var line && line != ".")
                note.Append(line).Append('\n');
            if (note.ToString().Trim() is { Length: > 0 } text)
                return text;
        }
    }
}
