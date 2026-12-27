using Anichron.Tools.Processes;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>
/// The scope check over a fixed set of files the mutate list leaves out, and a StrykerJS run that does
/// <see cref="Measures"/>, writes <see cref="Logs"/> to the output it is given, and exits <see cref="Status"/>.
/// </summary>
internal sealed class FakeScripts : IUiScripts
{
    public HashSet<string> OutOfScope { get; } = ["src/app/View.tsx", "src/shared/a.test.ts", "src/shared/types.d.ts", "src/i18n/locales/en.json"];

    public bool ScopeFails { get; set; }

    public List<IReadOnlyList<string>> ScopeChecks { get; } = [];

    public Task<IReadOnlyList<string>> OutOfScopeAsync(UiPaths paths, IReadOnlyList<string> files, CancellationToken ct)
    {
        ScopeChecks.Add(files);
        return ScopeFails
            ? throw new ToolStopException("the scope check failed")
            : Task.FromResult<IReadOnlyList<string>>([.. files.Where(OutOfScope.Contains)]);
    }

    public List<IReadOnlyList<string>> Runs { get; } = [];

    /// <summary>How long each run said it takes, in order.</summary>
    public List<TurnKind> Turns { get; } = [];

    public int Status { get; set; }

    public Action Measures { get; set; } = () => { };

    public string Logs { get; set; } = "";

    /// <summary>Whether each run was given an output, in order.</summary>
    public List<bool> Streamed { get; } = [];

    public async Task<int> StrykerAsync(UiPaths paths, TurnKind turn, IReadOnlyList<string> arguments, TextWriter? output, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Runs.Add(arguments);
        Turns.Add(turn);
        Streamed.Add(output is not null);
        Measures();
        if (output is not null)
            await output.WriteAsync(Logs.AsMemory(), ct);
        return Status;
    }
}
