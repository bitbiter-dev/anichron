using Anichron.Tools.Processes;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>Runs the repository's scripts through <paramref name="runner"/>.</summary>
/// <param name="runner">Starts the processes.</param>
internal sealed class UiScripts(IProcessRunner runner) : IUiScripts
{
    public async Task<IReadOnlyList<string>> OutOfScopeAsync(UiPaths paths, IReadOnlyList<string> files)
    {
        if (files.Count == 0)
            return [];
        var result = await runner.RunAsync(
            "pnpm", ["exec", "node", Path.Combine(paths.Root, "scripts", "ui-mutation-scope.mjs"), .. files], paths.Ui, CancellationToken.None);
        return result.ExitCode == 0
            ? result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            : throw new UiMutationStopException($"the scope check failed: {result.StandardError.TrimEnd()}");
    }

    public async Task<Tally> TallyAsync(UiPaths paths, string report)
    {
        var result = await runner.RunAsync(
            Path.Combine(paths.Root, "scripts", "mutation-report.sh"), ["tally", report], paths.Root, CancellationToken.None);
        if (result.ExitCode != 0)
            return new Tally(0, 0, "", result.StandardError.TrimEnd());
        var tally = JsonElement.Parse(result.StandardOutput);
        return new Tally(
            tally.GetProperty("detected").GetInt32(), tally.GetProperty("total").GetInt32(), tally.GetProperty("score").GetRawText(), null);
    }

    public async Task<int> StrykerAsync(UiPaths paths, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var sandboxes = JsonNode.Parse(await File.ReadAllTextAsync(paths.Config, ct))?["tempDirName"]?.GetValue<string>() ?? ".stryker-tmp";
        return await runner.RunAttachedAsync(
            Path.Combine(paths.Root, "scripts", "with-lock.sh"),
            ["heavy", "sh", "-c", "rm -rf \"$1\" && shift && exec \"$@\"", "sh", sandboxes, "pnpm", "exec", "stryker", "run", .. arguments],
            paths.Ui,
            new Dictionary<string, string>(),
            ct);
    }
}
