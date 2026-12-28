using System.Globalization;

namespace Anichron.Tools.Stryker.Runs;

/// <summary>Every recorded run, in the order they started.</summary>
/// <param name="Runs">The runs.</param>
/// <param name="Unreadable">How many files hold no record this version reads.</param>
internal sealed record RecordedRuns(IReadOnlyList<MutationRun> Runs, int Unreadable);

/// <summary>The recorded runs, a JSON file each under the common git directory, which every worktree shares and no commit holds.</summary>
/// <param name="commonDirectory">That directory.</param>
internal sealed class RunStore(string commonDirectory)
{
    public string Folder => Path.Combine(commonDirectory, "anichron-mutation-runs");

    private RecordFolder<MutationRun> Records => new(Folder);

    /// <summary>Writes the record of <paramref name="run"/>, which this process runs, over its earlier one.</summary>
    /// <param name="run">The run.</param>
    public void Save(MutationRun run)
        => Records.Save(string.Create(CultureInfo.InvariantCulture, $"{run.Started:yyyyMMdd'T'HHmmss}-{run.Stack}-{Environment.ProcessId}"), run);

    public RecordedRuns Read()
    {
        var (runs, unreadable) = Records.Read();
        return new RecordedRuns(runs, unreadable);
    }
}
