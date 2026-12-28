using Anichron.Tools.Stryker;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Anichron.Tools.Mutation;

/// <summary>One Stryker run of CI's plan: a job.</summary>
/// <param name="Name">The job's name.</param>
/// <param name="Project">The csproj's file name.</param>
/// <param name="Args">Its arguments for <c>scripts/stryker-sweep.sh</c>.</param>
/// <param name="Reason">Why its project runs whole, if it does.</param>
/// <param name="Takes">The files a shard after a split run's first takes from it, relative to <c>src/</c>.</param>
internal sealed record PlanEntry(string Name, string Project, IReadOnlyList<string> Args, string? Reason, IReadOnlyList<string>? Takes = null)
{
    /// <summary>The entry of a run of <paramref name="project"/>, named after it.</summary>
    /// <param name="project">The project.</param>
    /// <param name="part">What its name says after the project's, if anything.</param>
    /// <param name="args">Its arguments.</param>
    /// <param name="reason">Why the project runs whole, if it does.</param>
    /// <param name="takes">The files it takes from a split run's first shard, if it is a later one.</param>
    public static PlanEntry Of(string project, string? part, IReadOnlyList<string> args, string? reason, IReadOnlyList<string>? takes = null)
        => new(Path.GetFileNameWithoutExtension(project) + (part is null ? "" : $" ({part})"), Path.GetFileName(project), args, reason, takes);

    /// <summary>
    /// The plan as one line of JSON: <c>{"scope", "projects": [{"name", "project", "args", "artifact", "reason", "takes"}]}</c>,
    /// <c>artifact</c> the run's report (<see cref="ProjectReports"/>). A split run's shards follow one another, and those
    /// after the first have <c>takes</c>.
    /// </summary>
    /// <param name="scope"><c>full</c> or <c>changed</c>.</param>
    /// <param name="entries">The runs.</param>
    public static string Json(string scope, IEnumerable<PlanEntry> entries)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("scope", scope);
            json.WriteStartArray("projects");
            foreach (var entry in entries)
                entry.Write(json);
            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private void Write(Utf8JsonWriter json)
    {
        json.WriteStartObject();
        json.WriteString("name", Name);
        json.WriteString("project", Project);
        WriteStrings(json, "args", Args);
        json.WriteString("artifact", ProjectReports.Artifact(Name));
        if (Reason is not null)
            json.WriteString("reason", Reason);
        if (Takes is not null)
            WriteStrings(json, "takes", Takes);
        json.WriteEndObject();
    }

    private static void WriteStrings(Utf8JsonWriter json, string name, IReadOnlyList<string> values)
    {
        json.WriteStartArray(name);
        foreach (var value in values)
            json.WriteStringValue(value);
        json.WriteEndArray();
    }
}
