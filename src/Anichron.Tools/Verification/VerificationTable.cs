using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Verification;

/// <summary>What a check waits for before it runs.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Slot>))]
internal enum Slot
{
    /// <summary>Nothing.</summary>
    [JsonStringEnumMemberName("none")]
    None = 0,

    /// <summary>A turn in the light lock.</summary>
    [JsonStringEnumMemberName("light")]
    Light = 1,

    /// <summary>A turn in the heavy lock.</summary>
    [JsonStringEnumMemberName("heavy")]
    Heavy = 2,

    /// <summary>Nothing here: its command takes the heavy lock itself, step by step.</summary>
    [JsonStringEnumMemberName("own")]
    Own = 3,
}

/// <summary>What an agent can name for a check to run on.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Targets>))]
internal enum Targets
{
    [JsonStringEnumMemberName("none")]
    None = 0,

    /// <summary>Files or folders; a light check of files alone takes no slot.</summary>
    [JsonStringEnumMemberName("files")]
    Files = 1,

    /// <summary>Test projects, by their folder under <c>src/</c>.</summary>
    [JsonStringEnumMemberName("project")]
    Project = 2,
}

/// <summary>One check of <c>scripts/verification.json</c>.</summary>
/// <param name="Name">What an agent calls it.</param>
/// <param name="Command">The program and its arguments.</param>
/// <param name="Slot">What it waits for.</param>
/// <param name="Calls">The first words of the direct calls it replaces, <c>*</c> for any text (in the first word, within that word), which <c>scripts/verify-guard.sh</c> blocks.</param>
internal sealed record Check(string Name, IReadOnlyList<string> Command, Slot Slot, IReadOnlyList<IReadOnlyList<string>> Calls)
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

    /// <summary>The command's flags that pick tests, which make a light check take no slot.</summary>
    public IReadOnlyList<string> Selects { get; init; } = [];

    /// <summary>The check that must pass first in the whole run, which selects it too.</summary>
    public string? After { get; init; }

    /// <summary>
    /// The check that must have ended first in the whole run, passed or not, when that runs it. Unlike
    /// <see cref="After"/>, it neither selects that check nor skips this one.
    /// </summary>
    public string? WaitsFor { get; init; }

    /// <summary>The checks it names in <see cref="After"/> and <see cref="WaitsFor"/>.</summary>
    [JsonIgnore]
    public IEnumerable<string> Earlier => new[] { After, WaitsFor }.OfType<string>();

    /// <summary>Whether it runs against the E2E stack, built from the checkout for this one run (<see cref="E2EStack"/>).</summary>
    public bool Stack { get; init; }

    /// <summary>What an agent can name for it.</summary>
    public Targets Targets { get; init; }

    /// <summary>Whether <paramref name="file"/> is the script it runs, so that a change to it selects the check; never a heavy one.</summary>
    /// <param name="file">A path from the checkout's top level.</param>
    public bool RunsScript(string file) => Slot is Slot.None or Slot.Light && Directory is null && Command[0] == file;
}

/// <summary>Files that are checked alike.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Paths">Patterns of their paths, from the checkout's top level.</param>
/// <param name="Checks">The checks a change to one selects.</param>
internal sealed record Area(string Name, IReadOnlyList<string> Paths, IReadOnlyList<string> Checks)
{
    private readonly IReadOnlyList<Regex> patterns = [.. Paths.Select(path => new Regex(path, RegexOptions.None, TimeSpan.FromSeconds(1)))];

    /// <summary>The checks a change to one mentions without running them.</summary>
    public IReadOnlyList<string> Mentions { get; init; } = [];

    /// <summary>
    /// The unit test projects a change to one selects: names, <see cref="UnitTests.Dependents"/> or <see cref="UnitTests.All"/>.
    /// </summary>
    public IReadOnlyList<string> Tests { get; init; } = [];

    public bool Holds(string file)
        => patterns.Any(pattern => pattern.IsMatch(file));
}

/// <summary>A check a change selects or mentions.</summary>
/// <param name="Name">The check.</param>
/// <param name="Areas">The changed areas that name it.</param>
internal sealed record Picked(string Name, IReadOnlyList<string> Areas);

/// <summary>What a change selects.</summary>
/// <param name="Checks">The checks, in the table's order.</param>
/// <param name="Mentions">The checks it only mentions, in the table's order.</param>
/// <param name="Unknown">The changed files that lie in no area.</param>
internal sealed record Selection(IReadOnlyList<Picked> Checks, IReadOnlyList<Picked> Mentions, IReadOnlyList<string> Unknown);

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
    };

    /// <summary>Reads the table.</summary>
    /// <param name="json">Its text.</param>
    /// <exception cref="ToolStopException">It is no table, a path is no pattern, an area or a check names a check it does not list, or checks wait for each other.</exception>
    public static VerificationTable Parse(string json)
    {
        VerificationTable table;
        try
        {
            table = JsonSerializer.Deserialize<VerificationTable>(json, Format) ?? throw new JsonException("it is empty");
        }
        catch (JsonException error)
        {
            throw Refused(error);
        }
        catch (RegexParseException error)
        {
            throw Refused(error);
        }

        var named = table.Areas.SelectMany(area => area.Checks.Concat(area.Mentions).Select(name => ($"area {area.Name}", name)))
            .Concat(table.Checks.SelectMany(check => check.Earlier.Select(name => ($"check {check.Name}", name))));
        foreach (var (by, name) in named)
        {
            if (table.Checks.All(check => check.Name != name))
                throw new ToolStopException($"{File}: the {by} names {name}, which is no check");
        }

        var circle = table.Checks.Where(check => table.AllEarlier(check).Contains(check.Name)).Select(check => check.Name).ToList();
        return circle.Count == 0 ? table : throw new ToolStopException($"{File}: waiting for each other in a circle: {string.Join(", ", circle)}");
    }

    /// <summary>The names of the checks <paramref name="check"/> waits for, directly or through others.</summary>
    /// <param name="check">The check.</param>
    private HashSet<string> AllEarlier(Check check)
    {
        var earlier = new HashSet<string>();
        var next = new Queue<string>(check.Earlier);
        while (next.TryDequeue(out var name))
        {
            if (earlier.Add(name))
            {
                foreach (var before in Named(name).Earlier)
                    next.Enqueue(before);
            }
        }

        return earlier;
    }

    private static ToolStopException Refused(Exception error) => new($"{File}: {error.Message}");

    /// <summary>The check <paramref name="name"/>.</summary>
    /// <param name="name">Its name.</param>
    /// <exception cref="ToolStopException">There is none, exit code 2.</exception>
    public Check Named(string name)
        => Checks.FirstOrDefault(check => check.Name == name)
            ?? throw new ToolStopException($"no check is called {name}; there are {string.Join(", ", Checks.Select(check => check.Name))}", 2);

    /// <summary>What a change to <paramref name="files"/> selects.</summary>
    /// <param name="files">Their paths, from the checkout's top level.</param>
    public Selection Select(IReadOnlyList<string> files)
    {
        var touched = Areas.Where(area => files.Any(area.Holds))
            .Concat(Checks.Where(check => files.Any(check.RunsScript)).Select(check => new Area($"the script of {check.Name}", [], [check.Name])))
            .ToList();
        return new Selection(
            Pick(check => Selects(touched, check)),
            Pick(check => touched.Where(area => area.Mentions.Contains(check.Name))),
            [.. files.Where(file => !Areas.Any(area => area.Holds(file)))]);
    }

    private IReadOnlyList<Picked> Pick(Func<Check, IEnumerable<Area>> by)
        => [.. Checks.Select(check => new Picked(check.Name, [.. by(check).Select(area => area.Name)])).Where(picked => picked.Areas.Count > 0)];

    private IEnumerable<Area> Selects(IReadOnlyList<Area> touched, Check check)
        => touched.Where(area => Selects(area, check) || Checks.Any(later => later.After == check.Name && Selects(area, later)));

    private static bool Selects(Area area, Check check)
        => area.Checks.Contains(check.Name) || (check.Name == UnitTests.Check && area.Tests.Count > 0);
}
