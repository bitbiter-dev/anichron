using Anichron.Tools.Processes;

namespace Anichron.Tools.UiMutation;

/// <summary>The repository's own scripts the UI mutation commands call.</summary>
internal interface IUiScripts
{
    /// <summary>
    /// Each of <paramref name="files"/>, relative to the UI, that <c>stryker.config.json</c>'s mutate list leaves out
    /// (<c>scripts/ui-mutation-scope.mjs</c>). Throws <see cref="ToolStopException"/> when the check cannot run.
    /// </summary>
    /// <param name="paths">The checkout.</param>
    /// <param name="files">The files.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyList<string>> OutOfScopeAsync(UiPaths paths, IReadOnlyList<string> files, CancellationToken ct);

    /// <summary>
    /// Runs StrykerJS with <paramref name="arguments"/> in the UI under the heavy lock (<see cref="HeavyLock"/>),
    /// after clearing the sandboxes an aborted run left behind, and returns its exit code.
    /// </summary>
    /// <param name="paths">The checkout.</param>
    /// <param name="turn">How long it takes.</param>
    /// <param name="arguments">Its arguments after <c>stryker run</c>.</param>
    /// <param name="output">Where its output and error go as they come.</param>
    /// <param name="seed">Shuffles its tests.</param>
    /// <param name="ct">Kills the run.</param>
    Task<int> StrykerAsync(UiPaths paths, TurnKind turn, IReadOnlyList<string> arguments, TextWriter output, int seed, CancellationToken ct);
}
