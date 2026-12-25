using System.Globalization;
using System.Text.Json;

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

    private static JsonSerializerOptions Format => new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>Writes the record of <paramref name="run"/>, which this process runs, over its earlier one.</summary>
    /// <param name="run">The run.</param>
    public void Save(MutationRun run)
    {
        Directory.CreateDirectory(Folder);
        var file = Path.Combine(Folder, string.Create(CultureInfo.InvariantCulture, $"{run.Started:yyyyMMdd'T'HHmmss}-{run.Stack}-{Environment.ProcessId}.json"));
        var written = $"{file}.tmp";
        File.WriteAllText(written, JsonSerializer.Serialize(run, Format));
        File.Move(written, file, overwrite: true);
    }

    public RecordedRuns Read()
    {
        if (!Directory.Exists(Folder))
            return new RecordedRuns([], 0);
        var runs = new List<MutationRun>();
        var unreadable = 0;
        foreach (var file in Directory.EnumerateFiles(Folder, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                runs.Add(JsonSerializer.Deserialize<MutationRun>(File.ReadAllText(file), Format) ?? throw new JsonException());
            }
            catch (JsonException)
            {
                unreadable++;
            }
        }

        return new RecordedRuns(runs, unreadable);
    }
}
