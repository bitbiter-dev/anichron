using Anichron.Tools.Stryker;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Anichron.Tools.Mutation;

/// <summary>One Stryker run of CI's plan.</summary>
/// <param name="Name">The job's name.</param>
/// <param name="Project">The csproj's file name.</param>
/// <param name="Args">Its arguments for <c>scripts/stryker-sweep.sh</c>.</param>
/// <param name="Reason">Why it runs whole, if it does.</param>
internal sealed record PlanEntry(string Name, string Project, IReadOnlyList<string> Args, string? Reason)
{
    /// <summary>
    /// The plan as one line of JSON: <c>{"scope", "projects": [{"name", "project", "args", "artifact", "reason"}]}</c>,
    /// <c>artifact</c> the run's report (<see cref="ProjectReports"/>).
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
        json.WriteStartArray("args");
        foreach (var arg in Args)
            json.WriteStringValue(arg);
        json.WriteEndArray();
        json.WriteString("artifact", ProjectReports.Artifact(Name));
        if (Reason is not null)
            json.WriteString("reason", Reason);
        json.WriteEndObject();
    }
}
