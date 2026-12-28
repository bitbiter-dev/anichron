using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Verification;

/// <summary>What a check waits for before it runs.</summary>
internal enum Slot
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>A turn in the light lock.</summary>
    Light = 1,

    /// <summary>A turn in the heavy lock.</summary>
    Heavy = 2,

    /// <summary>Nothing here: its command takes the heavy lock itself, step by step.</summary>
    Own = 3,
}

/// <summary>What an agent can name for a check to run on.</summary>
internal enum Targets
{
    None = 0,

    /// <summary>Files; a light check of some takes no slot.</summary>
    Files = 1,

    /// <summary>Test projects, by their folder under <c>src/</c>.</summary>
    Project = 2,
}

/// <summary>One check of <c>scripts/verification.json</c>.</summary>
/// <param name="Name">What an agent calls it.</param>
/// <param name="Command">The program and its arguments.</param>
/// <param name="Slot">What it waits for.</param>
/// <param name="Calls">The direct calls it replaces, which <c>scripts/verify-guard.sh</c> blocks.</param>
internal sealed record Check(string Name, IReadOnlyList<string> Command, Slot Slot, IReadOnlyList<string> Calls)
{
    /// <summary>Where it runs, from the checkout's top level, or <c>null</c> for there.</summary>
    public string? Directory { get; init; }

    /// <summary>The arguments that make it judge, which a fix leaves out.</summary>
    public IReadOnlyList<string> Judge { get; init; } = [];

    /// <summary>The arguments that make it repair, or <c>null</c> when it cannot.</summary>
    public IReadOnlyList<string>? Fix { get; init; }

    /// <summary>The arguments of a run without a target.</summary>
    public IReadOnlyList<string> All { get; init; } = [];

    /// <summary>The arguments before named files.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>What an agent can name for it.</summary>
    public Targets Targets { get; init; }
}

/// <summary>Files that are checked alike.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Paths">Patterns of their paths, from the checkout's top level.</param>
/// <param name="Checks">The checks a change to one selects.</param>
/// <param name="Mentions">The checks a change to one mentions without running them.</param>
internal sealed record Area(string Name, IReadOnlyList<string> Paths, IReadOnlyList<string> Checks, IReadOnlyList<string>? Mentions = null)
{
    public bool Holds(string file) => Paths.Any(pattern => Regex.IsMatch(file, pattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking));
}

/// <summary>What a change selects.</summary>
/// <param name="Checks">The checks, in the table's order.</param>
/// <param name="Mentions">The names of the checks it only mentions, in the table's order.</param>
/// <param name="Unknown">The changed files that lie in no area.</param>
internal sealed record Selection(IReadOnlyList<Check> Checks, IReadOnlyList<string> Mentions, IReadOnlyList<string> Unknown);

/// <summary>The checks and areas of <c>scripts/verification.json</c>, which the hook reads too.</summary>
/// <param name="Checks">The checks.</param>
/// <param name="Areas">The areas; a file can lie in several.</param>
internal sealed record VerificationTable(IReadOnlyList<Check> Checks, IReadOnlyList<Area> Areas)
{
    /// <summary>Its path from the checkout's top level.</summary>
    public const string File = "scripts/verification.json";

    private static JsonSerializerOptions Format => new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Reads the table.</summary>
    /// <param name="json">Its text.</param>
    /// <exception cref="ToolStopException">It is no table, or an area names a check it does not list.</exception>
    public static VerificationTable Parse(string json)
    {
        VerificationTable table;
        try
        {
            table = JsonSerializer.Deserialize<VerificationTable>(json, Format) ?? throw new JsonException("it is empty");
        }
        catch (JsonException error)
        {
            throw new ToolStopException($"{File}: {error.Message}");
        }

        foreach (var area in table.Areas)
        {
            if (area.Checks.Concat(area.Mentions ?? []).FirstOrDefault(name => table.Checks.All(check => check.Name != name)) is { } unknown)
                throw new ToolStopException($"{File}: the area {area.Name} names {unknown}, which is no check");
        }

        return table;
    }

    /// <summary>What a change to <paramref name="files"/> selects.</summary>
    /// <param name="files">Their paths, from the checkout's top level.</param>
    public Selection Select(IReadOnlyList<string> files)
    {
        var touched = Areas.Where(area => files.Any(area.Holds)).ToList();
        return new Selection(
            [.. Checks.Where(check => touched.Exists(area => area.Checks.Contains(check.Name)))],
            [.. Checks.Select(check => check.Name).Where(name => touched.Exists(area => area.Mentions?.Contains(name) == true))],
            [.. files.Where(file => !Areas.Any(area => area.Holds(file)))]);
    }
}
