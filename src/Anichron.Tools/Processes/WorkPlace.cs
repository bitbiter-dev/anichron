using System.Globalization;

namespace Anichron.Tools.Processes;

/// <summary>
/// When the work on the checked-out branch first asked for a machine lock, which orders its runs among other work's
/// (<see cref="TurnOrder"/>). It is kept in the branch's section of the git config, which every worktree shares and
/// which goes with the branch.
/// </summary>
/// <param name="git">The checkout.</param>
/// <param name="clock">Tells the time.</param>
/// <param name="say">Where it says that the time could not be kept.</param>
internal sealed class WorkPlace(GitCli git, TimeProvider clock, TextWriter say)
{
    private const string format = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>The time, set to now when there is none; <c>null</c> on <c>master</c>, on a detached HEAD, or when it could not be kept.</summary>
    /// <param name="ct">A signal.</param>
    public async Task<DateTimeOffset?> SinceAsync(CancellationToken ct)
    {
        if (await git.BranchAsync(ct) is not { } branch || branch == "master")
            return null;
        var setting = $"branch.{branch}.anichronSince";
        if (await ReadAsync(setting, ct) is { } kept)
            return kept;
        var failure = await git.SetAsync(setting, Text(clock.GetUtcNow()), ct);
        var since = await ReadAsync(setting, ct);
        if (since is null)
            await say.WriteLineAsync($"the time this branch's work began could not be kept, so this run counts from its arrival: {failure}".AsMemory(), ct);
        return since;
    }

    /// <summary>The time as the config keeps it, whose order as text is the order in time.</summary>
    /// <param name="since">The time.</param>
    public static string Text(DateTimeOffset since) => since.UtcDateTime.ToString(format, CultureInfo.InvariantCulture);

    private async Task<DateTimeOffset?> ReadAsync(string setting, CancellationToken ct)
        => DateTimeOffset.TryParseExact(
            await git.SettingAsync(setting, ct), format, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var since)
            ? since
            : null;
}
