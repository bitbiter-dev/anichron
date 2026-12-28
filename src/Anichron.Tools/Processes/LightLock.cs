namespace Anichron.Tools.Processes;

/// <summary>The machine's lock for checks that load it for a minute or so, beside <see cref="HeavyLock"/>.</summary>
internal static class LightLock
{
    /// <summary>The lock, held by as many commands at once as this clone's git config sets, one unless it does.</summary>
    /// <param name="git">Reads the setting, which every worktree of the clone shares.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The setting is no whole number of at least 1.</exception>
    public static Task<MachineLock> LockAsync(GitCli git, CancellationToken ct)
        => MachineLock.ConfiguredAsync(git, "light", "anichron.lightSlots", 1, ct);
}
