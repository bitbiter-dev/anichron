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
/// <param name="Mutates">
/// The files it has to mutate, relative to <c>src/</c>: of those <paramref name="Args"/> names, the ones git lists and the
/// setup does not exclude. <c>null</c> for a whole run, its first shard and a <c>(changed tests)</c> run.
/// </param>
internal sealed record PlanEntry(string Name, string Project, IReadOnlyList<string> Args, string? Reason, IReadOnlyList<string>? Mutates = null)
{
    /// <summary>The entry of a run of <paramref name="project"/>, named after it.</summary>
    /// <param name="project">The project.</param>
    /// <param name="part">What its name says after the project's, if anything.</param>
    /// <param name="args">Its arguments.</param>
    /// <param name="reason">Why the project runs whole, if it does.</param>
    /// <param name="mutates">The files it has to mutate, when it names its files.</param>
    public static PlanEntry Of(string project, string? part, IReadOnlyList<string> args, string? reason, IReadOnlyList<string>? mutates = null)
        => new(Path.GetFileNameWithoutExtension(project) + (part is null ? "" : $" ({part})"), Path.GetFileName(project), args, reason, mutates);

    /// <summary>
    /// The plan as one line of JSON: <c>{"scope", "projects": [{"name", "project", "args", "artifact", "reason", "mutates"}]}</c>,
    /// <c>artifact</c> the run's report (<see cref="ProjectReports"/>). A split run's first shard
    /// comes before its others, and a <c>(changed tests)</c> run after them.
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
        if (Mutates is not null)
            WriteStrings(json, "mutates", Mutates);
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
