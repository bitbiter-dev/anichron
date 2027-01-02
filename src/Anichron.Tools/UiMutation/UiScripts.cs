using Anichron.Tools.Processes;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>Runs the repository's scripts through <paramref name="runner"/>.</summary>
/// <param name="runner">Starts the processes.</param>
internal sealed class UiScripts(IProcessRunner runner) : IUiScripts
{
    /// <summary>The variable <c>stryker/vitest.config.ts</c> reads the shuffle seed from.</summary>
    public const string SeedVariable = "ANICHRON_SHUFFLE_SEED";

    public async Task<IReadOnlyList<string>> OutOfScopeAsync(UiPaths paths, IReadOnlyList<string> files, CancellationToken ct)
    {
        if (files.Count == 0)
            return [];
        var result = await runner.RunAsync(
            "pnpm", ["exec", "node", Path.Combine(paths.Root, "scripts", "ui-mutation-scope.mjs"), .. files], paths.Ui, ct);
        return result.ExitCode == 0
            ? result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            : throw new ToolStopException($"the scope check failed: {result.StandardError.TrimEnd()}");
    }

    public async Task<int> StrykerAsync(UiPaths paths, TurnKind turn, IReadOnlyList<string> arguments, TextWriter output, int seed, CancellationToken ct)
    {
        var sandboxes = JsonNode.Parse(await File.ReadAllTextAsync(paths.Config, ct))?["tempDirName"]?.GetValue<string>() ?? ".stryker-tmp";
        return await HeavyLock.RunAsync(
            runner,
            turn,
            $"ui-mutation: {string.Join(' ', ["stryker", "run", .. arguments])}",
            ["sh", "-c", "rm -rf \"$1\" && shift && exec \"$@\"", "sh", sandboxes, "pnpm", "exec", "stryker", "run", .. arguments],
            paths.Ui,
            new Dictionary<string, string> { [SeedVariable] = seed.ToString(CultureInfo.InvariantCulture) },
            output,
            ct);
    }
}
