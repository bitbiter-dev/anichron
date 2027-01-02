using Anichron.Tools.Stryker;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>
/// The incremental baseline in <paramref name="directory"/>: <c>stryker-incremental.json</c>, with the
/// commit it was measured on (<c>.commit</c>), the setup fingerprint it was measured under (<c>.setup</c>) and, from a
/// shard, the mutants its run re-tested (<c>.retests</c>).
/// </summary>
/// <param name="directory">The directory holding the files.</param>
internal sealed class BaselineFiles(string directory)
{
    public const string Name = "stryker-incremental";

    public string Directory => directory;

    public string Report => Path.Combine(directory, $"{Name}.json");

    public string CommitFile => Path.Combine(directory, $"{Name}.commit");

    public string SetupFile => Path.Combine(directory, $"{Name}.setup");

    public string ReTestsFile => Path.Combine(directory, $"{Name}.retests");

    public bool Exists => File.Exists(Report);

    /// <summary>Those of the report, its commit, its setup and its re-tests that exist.</summary>
    public IEnumerable<string> Present => new[] { Report, CommitFile, SetupFile, ReTestsFile }.Where(File.Exists);

    public string? Commit => Read(CommitFile);

    public string? Setup => Read(SetupFile);

    public int? ReTests => Read(ReTestsFile) is { } count ? int.Parse(count, System.Globalization.CultureInfo.InvariantCulture) : null;

    /// <summary>Records what the run re-tested, or that it logged nothing.</summary>
    /// <param name="count">The re-tests, or <c>null</c>.</param>
    public void RecordReTests(int? count)
    {
        if (count is { } reTests)
            File.WriteAllText(ReTestsFile, $"{reTests.ToString(System.Globalization.CultureInfo.InvariantCulture)}\n");
        else
            Delete(ReTestsFile);
    }

    /// <summary>Deletes the report, its commit, its setup and its re-tests.</summary>
    public void Discard()
    {
        Delete(Report);
        Delete(ReTestsFile);
        Forget();
    }

    /// <summary>Deletes the commit and the setup, so nothing says what the report measured.</summary>
    public void Forget()
    {
        Delete(CommitFile);
        Delete(SetupFile);
    }

    /// <summary>Records what the report measured.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="setup">The setup fingerprint.</param>
    public void Record(string commit, string setup)
    {
        File.WriteAllText(CommitFile, $"{commit}\n");
        File.WriteAllText(SetupFile, $"{setup}\n");
    }

    /// <summary>
    /// Moves <paramref name="source"/>'s report here, with <paramref name="commit"/> as its commit and no setup, and
    /// drops its errored mutants (<see cref="DropErrored"/>).
    /// </summary>
    /// <param name="source">Where the report was fetched to.</param>
    /// <param name="commit">The commit it was measured on, or <c>null</c> when unknown here.</param>
    public void Place(BaselineFiles source, string? commit)
    {
        PlaceReport(source);
        DropErrored();
        File.Delete(SetupFile);
        if (commit is null)
            File.Delete(CommitFile);
        else
            File.WriteAllText(CommitFile, $"{commit}\n");
    }

    /// <summary>Removes the report's errored mutants (<see cref="Tally.IsErrored"/>), so the next run re-tests them.</summary>
    public void DropErrored() => Drop(mutant => Tally.IsErrored(StrykerReport.Status(mutant)));

    /// <summary>Removes the report's undetected mutants (<see cref="Undetected"/>), so the next run re-tests them.</summary>
    public void DropUndetected() => Drop(Undetected.Is);

    private void Drop(Predicate<JsonNode> dropped)
    {
        var report = JsonNode.Parse(File.ReadAllText(Report))!;
        foreach (var mutants in report["files"]?.AsObject().Select(file => file.Value!["mutants"]!.AsArray()) ?? [])
            mutants.RemoveAll(mutant => dropped(mutant!));
        File.WriteAllText(Report, report.ToJsonString());
    }

    /// <summary>Moves <paramref name="source"/>'s report here, leaving the commit and setup as they are.</summary>
    /// <param name="source">Where the report was fetched to.</param>
    public void PlaceReport(BaselineFiles source)
    {
        System.IO.Directory.CreateDirectory(directory);
        File.Move(source.Report, Report, overwrite: true);
    }

    /// <summary>Dates the report to the epoch, so <see cref="WrittenSincePinned"/> tells whether a run rewrote it.</summary>
    public void Pin()
    {
        if (Exists)
            File.SetLastWriteTimeUtc(Report, DateTime.UnixEpoch);
    }

    public bool WrittenSincePinned => Exists && File.GetLastWriteTimeUtc(Report) > DateTime.UnixEpoch;

    private void Delete(string file)
    {
        if (System.IO.Directory.Exists(directory))
            File.Delete(file);
    }

    private static string? Read(string file)
    {
        var text = File.Exists(file) ? File.ReadAllText(file).Trim() : "";
        return text.Length == 0 ? null : text;
    }
}
