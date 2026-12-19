using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>
/// The scope check over a fixed set of files the mutate list leaves out, a canned tally, and a StrykerJS run that does
/// <see cref="Measures"/> and exits <see cref="Status"/>.
/// </summary>
internal sealed class FakeScripts : IUiScripts
{
    public HashSet<string> OutOfScope { get; } = ["src/app/View.tsx", "src/shared/a.test.ts", "src/shared/types.d.ts", "src/i18n/locales/en.json"];

    public bool ScopeFails { get; set; }

    public Tally Tally { get; set; } = new(0, 0, "0", "no tally");

    public List<IReadOnlyList<string>> ScopeChecks { get; } = [];

    public Task<IReadOnlyList<string>> OutOfScopeAsync(UiPaths paths, IReadOnlyList<string> files)
    {
        ScopeChecks.Add(files);
        return ScopeFails
            ? throw new UiMutationStopException("the scope check failed")
            : Task.FromResult<IReadOnlyList<string>>([.. files.Where(OutOfScope.Contains)]);
    }

    public Task<Tally> TallyAsync(UiPaths paths, string report) => Task.FromResult(Tally);

    public List<IReadOnlyList<string>> Runs { get; } = [];

    public int Status { get; set; }

    public Action Measures { get; set; } = () => { };

    public Task<int> StrykerAsync(UiPaths paths, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Runs.Add(arguments);
        Measures();
        return Task.FromResult(Status);
    }
}
