namespace Anichron.Tools.UiMutation;

/// <summary>
/// The incremental baseline in <paramref name="directory"/>: <c>stryker-incremental.json</c>, with the
/// commit it was measured on (<c>.commit</c>) and the setup fingerprint it was measured under (<c>.setup</c>).
/// </summary>
/// <param name="directory">The directory holding the files.</param>
internal sealed class BaselineFiles(string directory)
{
    public const string Name = "stryker-incremental";

    public string Directory => directory;

    public string Report => Path.Combine(directory, $"{Name}.json");

    public string CommitFile => Path.Combine(directory, $"{Name}.commit");

    public string SetupFile => Path.Combine(directory, $"{Name}.setup");

    public bool Exists => File.Exists(Report);

    public string? Commit => Read(CommitFile);

    public string? Setup => Read(SetupFile);

    /// <summary>Deletes the report, its commit and its setup.</summary>
    public void Discard()
    {
        Delete(Report);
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

    /// <summary>Moves <paramref name="source"/>'s report here, with <paramref name="commit"/> as its commit and no setup.</summary>
    /// <param name="source">Where the report was fetched to.</param>
    /// <param name="commit">The commit it was measured on, or <c>null</c> when unknown here.</param>
    public void Place(BaselineFiles source, string? commit)
    {
        PlaceReport(source);
        File.Delete(SetupFile);
        if (commit is null)
            File.Delete(CommitFile);
        else
            File.WriteAllText(CommitFile, $"{commit}\n");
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
