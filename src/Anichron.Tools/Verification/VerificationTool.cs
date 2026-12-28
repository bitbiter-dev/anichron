namespace Anichron.Tools.Verification;

/// <summary>
/// The <c>verify</c> tool: <c>&lt;checkout&gt; [&lt;check&gt; [--fix] [&lt;target&gt;...] [-- &lt;flag&gt;...]]</c>
/// (<c>scripts/verify.sh</c>).
/// </summary>
internal static class VerificationTool
{
    /// <summary>Runs the named check, or without one every check the change selects, and returns the exit code.</summary>
    /// <param name="arguments">The checkout, then what the agent gave.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A usage error, exit code 2.</exception>
    public static async Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
    {
        var root = arguments[0];
        var table = VerificationTable.Parse(await File.ReadAllTextAsync(Path.Combine(root, VerificationTable.File), ct));
        var git = new GitCli(seams.Runner, root, seams.Log);
        var runner = new CheckRunner(git, seams with { WorkingDirectory = root });
        if (arguments.Count == 1)
        {
            var mergeBase = await git.MergeBaseAsync("origin/master", ct)
                ?? throw new ToolStopException("no merge-base with origin/master; fetch it first", 2);
            var changed = await git.ChangedAsync(mergeBase, [], deleted: true, ct);
            return await runner.RecordAsync(true, () => new WholeRun(table, root, changed, runner, seams).RunAsync(ct), ct);
        }

        var check = table.Named(arguments[1]);
        string[] own = [.. arguments.Skip(2).TakeWhile(argument => argument != "--")];
        string[] flags = [.. arguments.Skip(2 + own.Length + 1)];
        string[] targets = [.. own.Where(argument => argument != "--fix")];
        if (targets.FirstOrDefault(target => target.StartsWith('-')) is { } unknown)
            throw new ToolStopException($"unknown option {unknown}; a flag of the check's own command goes after --", 2);
        var call = CheckCall.Of(check, own.Contains("--fix"), targets, flags, root, seams.WorkingDirectory);
        return await runner.RecordAsync(false, async () => (await runner.CheckAsync(check.Name, call, null, ct)).ExitCode!.Value, ct);
    }
}
