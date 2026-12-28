namespace Anichron.Tools.Verification;

/// <summary>One run of a check.</summary>
/// <param name="Command">The program and its arguments.</param>
/// <param name="Directory">Where it runs.</param>
/// <param name="Slot">What it waits for.</param>
internal sealed record CheckCall(IReadOnlyList<string> Command, string Directory, Slot Slot)
{
    /// <summary>The run of <paramref name="check"/> on what an agent named.</summary>
    /// <param name="check">The check.</param>
    /// <param name="fix">Whether it repairs instead of judging.</param>
    /// <param name="targets">Files, from <paramref name="caller"/>, or project folders under <c>src/</c>; none for everything.</param>
    /// <param name="flags">The command's own flags, passed on unchanged.</param>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="caller">The directory the agent started from.</param>
    /// <exception cref="ToolStopException">The check takes no target or has no fix, exit code 2.</exception>
    public static CheckCall Of(Check check, bool fix, IReadOnlyList<string> targets, IReadOnlyList<string> flags, string root, string caller)
    {
        if (fix && check.Fix is null)
            throw new ToolStopException($"{check.Name} has no --fix", 2);
        if (targets.Count > 0 && check.Targets == Targets.None)
            throw new ToolStopException($"{check.Name} takes no target", 2);

        var directory = check.Directory is null ? root : Path.Combine(root, check.Directory);
        var scope = (targets.Count, check.Targets) switch
        {
            (0, _) => check.All,
            (_, Targets.Project) => targets.SelectMany(project => new[] { "--project", $"src/{project}" }),
            _ => check.Files.Concat(targets.Select(file => Path.GetRelativePath(directory, Path.Combine(caller, file)))),
        };
        var scoped = flags.Any(Selects) || (targets.Count > 0 && check.Targets == Targets.Files);
        return new CheckCall(
            [.. check.Command, .. fix ? check.Fix! : check.Judge, .. scope, .. flags],
            directory,
            scoped && check.Slot == Slot.Light ? Slot.None : check.Slot);
    }

    /// <summary>Whether <paramref name="flag"/> picks tests; one that only leaves some out still runs nearly all.</summary>
    /// <param name="flag">A flag of the test command.</param>
    private static bool Selects(string flag)
        => flag.StartsWith("--filter-", StringComparison.Ordinal) && !flag.StartsWith("--filter-not-", StringComparison.Ordinal);
}
