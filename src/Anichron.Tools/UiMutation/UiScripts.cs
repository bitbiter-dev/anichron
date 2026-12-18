using Anichron.Tools.Processes;
using System.Text.Json;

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
}
