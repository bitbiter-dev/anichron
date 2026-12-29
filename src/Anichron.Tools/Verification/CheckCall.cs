namespace Anichron.Tools.Verification;

/// <summary>One run of a check.</summary>
/// <param name="Command">The program and its arguments; a script by its full path.</param>
/// <param name="Directory">Where it runs.</param>
/// <param name="Slot">What it waits for.</param>
internal sealed record CheckCall(IReadOnlyList<string> Command, string Directory, Slot Slot)
{
    private const string projectFile = ".csproj";

    /// <summary>Whether it runs against the checkout's <see cref="E2EStack"/>.</summary>
    public bool Stack { get; init; }

    /// <summary>The run of <paramref name="check"/> on what an agent named.</summary>
    /// <param name="check">The check.</param>
    /// <param name="fix">Whether it repairs instead of judging.</param>
    /// <param name="targets">Files, from <paramref name="caller"/>, or one project folder under <c>src/</c>; none for everything.</param>
    /// <param name="flags">The command's own flags, passed on unchanged.</param>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="caller">The directory the agent started from.</param>
    /// <exception cref="ToolStopException">The check takes no target, has no fix or runs no such tests, or a file is missing, exit code 2.</exception>
    public static CheckCall Of(Check check, bool fix, IReadOnlyList<string> targets, IReadOnlyList<string> flags, string root, string caller)
    {
        if (fix && check.Fix is null)
            throw new ToolStopException($"{check.Name} has no --fix", 2);
        if (targets.Count > 0 && check.Targets == Targets.None)
            throw new ToolStopException($"{check.Name} takes no target", 2);

        if (check.Name == UnitTests.Check && flags.Any(flag => flag.Contains("TestSuite=", StringComparison.Ordinal)))
            throw new ToolStopException($"{check.Name} runs the unit tests; the integration tests are scripts/verify.sh {UnitTests.Integration}", 2);

        var directory = check.Directory is null ? root : Path.Combine(root, check.Directory);
        string[] named = check.Targets == Targets.Files ? [.. targets.Select(target => Existing(target, directory, caller))] : [];
        var scope = (targets.Count, check.Targets) switch
        {
            (0, _) => check.All,
            (_, Targets.Project) => ["--project", $"src/{ProjectOf(targets[0])}"],
            _ => check.Files.Concat(named),
        };
        var namesOnlyFiles = named.Length > 0 && !named.Any(target => target.EndsWith('/'));
        var scoped = flags.Any(flag => check.Selects.Contains(flag.Split('=')[0])) || namesOnlyFiles;
        return new CheckCall(
            [check.Command[0].Contains('/') ? Path.Combine(directory, check.Command[0]) : check.Command[0], .. check.Command.Skip(1), .. fix ? check.Fix! : check.Judge, .. scope, .. flags],
            directory,
            scoped && check.Slot == Slot.Light ? Slot.None : check.Slot)
        {
            Stack = check.Stack,
        };
    }

    /// <summary>A named file or folder from where the check runs, a folder with the slash <c>dotnet format</c> knows it by.</summary>
    /// <param name="target">What the agent named.</param>
    /// <param name="directory">Where the check runs.</param>
    /// <param name="caller">The directory the agent started from.</param>
    /// <exception cref="ToolStopException">There is none, exit code 2.</exception>
    private static string Existing(string target, string directory, string caller)
    {
        var path = Path.Combine(caller, target);
        var relative = Path.GetRelativePath(directory, path);
        if (System.IO.Directory.Exists(path))
            return $"{relative.TrimEnd('/')}/";
        return File.Exists(path) ? relative : throw new ToolStopException($"there is no {target}", 2);
    }

    /// <summary>The project's folder under <c>src/</c>, of its name, its folder's path or its file's.</summary>
    /// <param name="target">What the agent named.</param>
    private static string ProjectOf(string target)
    {
        var name = Path.GetFileName(target.TrimEnd('/'));
        return name.EndsWith(projectFile, StringComparison.Ordinal) ? name[..^projectFile.Length] : name;
    }
}
