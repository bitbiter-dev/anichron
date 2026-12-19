using System.Text.Json;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Dod;

/// <summary>Why a row was triggered.</summary>
/// <param name="Path">The changed path that triggered it, or <c>null</c> for an <c>always</c> row.</param>
/// <param name="Reason">How.</param>
internal sealed record Trigger(string? Path, string Reason);

/// <summary>
/// <c>.claude/docs/dod-triggers.json</c>: which changed paths and lines trigger each gated row.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>areas</c>: name -&gt; <c>paths</c> (regexes on changed paths) and <c>quiet</c> (paths that trigger nothing by themselves).</item>
/// <item>
/// <c>rows</c>: gated row id -&gt; <c>area</c>, and any of <c>always</c>, <c>inArea</c> (every path of its area),
/// <c>paths</c>, and <c>lines</c> (each a <c>pattern</c> on added or removed lines, optionally only in <c>paths</c>).
/// </item>
/// <item><c>linesIgnored</c>: paths whose lines no <c>lines</c> pattern reads.</item>
/// </list>
/// <para>
/// A path in no area triggers every gated row. A path that triggers none of its area's rows, and is not <c>quiet</c>,
/// triggers them all. A gated row with no entry is always triggered. The table at the PR's base triggers too.
/// </para>
/// </remarks>
internal sealed class TriggerTable
{
    private readonly Dictionary<string, Area> areas;
    private readonly Dictionary<string, Row> rows;
    private readonly IReadOnlyList<Regex> linesIgnored;

    private TriggerTable(Dictionary<string, Area> areas, Dictionary<string, Row> rows, IReadOnlyList<Regex> linesIgnored)
    {
        this.areas = areas;
        this.rows = rows;
        this.linesIgnored = linesIgnored;
    }

    public IReadOnlyCollection<string> RowIds => rows.Keys;

    /// <summary>The rows whose area is not in the table.</summary>
    public IEnumerable<string> RowsWithoutArea => rows.Where(row => !areas.ContainsKey(row.Value.Area)).Select(row => row.Key);

    /// <summary>The paths a row's <c>paths</c> match.</summary>
    /// <param name="id">The row.</param>
    public Func<string, bool> PathsOf(string id)
        => rows.TryGetValue(id, out var row) ? path => Any(row.Paths, path) : _ => false;

    /// <summary>Reads the table.</summary>
    /// <param name="json">Its text.</param>
    /// <exception cref="DodStopException">It is not a valid table.</exception>
    public static TriggerTable Parse(string json)
    {
        try
        {
            var file = JsonSerializer.Deserialize<TableJson>(json, Json)!;
            return new TriggerTable(
                file.Areas.ToDictionary(area => area.Key, area => new Area(Regexes(area.Value.Paths), Regexes(area.Value.Quiet))),
                file.Rows.ToDictionary(
                    row => row.Key,
                    row => new Row(
                        row.Value.Area,
                        row.Value.Always,
                        row.Value.InArea,
                        Regexes(row.Value.Paths),
                        [.. (row.Value.Lines ?? []).Select(line => new LinePattern(Compiled(line.Pattern), Regexes(line.Paths)))])),
                Regexes(file.LinesIgnored));
        }
        catch (Exception e) when (e is JsonException or ArgumentException or NullReferenceException)
        {
            throw new DodStopException($"{Definition.TriggersPath} is not a valid trigger table: {e.Message}");
        }
    }

    /// <summary>The rows <paramref name="files"/> trigger, each with why, in the table's order.</summary>
    /// <param name="files">The changed files.</param>
    /// <param name="gated">Every gated row's id, in the order a path in no area triggers them.</param>
    public Dictionary<string, List<Trigger>> Triggered(IReadOnlyList<FileDiff> files, IReadOnlyList<string> gated)
    {
        var triggered = new Dictionary<string, List<Trigger>>();
        foreach (var (id, _) in rows.Where(row => row.Value.Always))
            Add(triggered, id, new Trigger(null, "always"));

        foreach (var file in files)
        {
            var inAreas = areas.Where(area => Any(area.Value.Paths, file.Path)).Select(area => area.Key).ToList();
            if (inAreas.Count == 0)
            {
                foreach (var id in gated)
                    Add(triggered, id, new Trigger(file.Path, $"{file.Path} is in no area"));
                continue;
            }

            var hits = rows.Where(row => Hits(row.Value, file, inAreas)).Select(row => row.Key).ToList();
            foreach (var id in hits)
                Add(triggered, id, new Trigger(file.Path, file.Path));

            foreach (var area in inAreas.Where(area => !Any(areas[area].Quiet, file.Path) && !hits.Any(id => rows[id].Area == area)))
            {
                foreach (var (id, _) in rows.Where(row => row.Value.Area == area))
                    Add(triggered, id, new Trigger(file.Path, $"{file.Path} is in area {area} and triggers none of its rows"));
            }
        }

        return triggered;
    }

    /// <summary>Adds what <paramref name="more"/> triggered to <paramref name="triggered"/>.</summary>
    /// <param name="triggered">The rows so far.</param>
    /// <param name="more">Another table's rows.</param>
    public static void Merge(Dictionary<string, List<Trigger>> triggered, Dictionary<string, List<Trigger>> more)
    {
        foreach (var (id, triggers) in more)
        {
            foreach (var trigger in triggers)
                Add(triggered, id, trigger);
        }
    }

    private bool Hits(Row row, FileDiff file, List<string> inAreas)
        => (row.InArea && inAreas.Contains(row.Area))
            || Any(row.Paths, file.Path)
            || (!Any(linesIgnored, file.Path) && row.Lines.Any(line => (line.Paths.Count == 0 || Any(line.Paths, file.Path)) && file.Lines.Any(line.Pattern.IsMatch)));

    private static void Add(Dictionary<string, List<Trigger>> triggered, string id, Trigger trigger)
    {
        if (!triggered.TryGetValue(id, out var triggers))
            triggered[id] = triggers = [];
        if (!triggers.Contains(trigger))
            triggers.Add(trigger);
    }

    private static bool Any(IReadOnlyList<Regex> patterns, string path) => patterns.Any(pattern => pattern.IsMatch(path));

    private static List<Regex> Regexes(List<string>? patterns) => [.. (patterns ?? []).Select(Compiled)];

    private static Regex Compiled(string pattern) => new(pattern, RegexOptions.None, TimeSpan.FromSeconds(1));

    private static JsonSerializerOptions Json => new(JsonSerializerDefaults.Web);

    private sealed record Area(IReadOnlyList<Regex> Paths, IReadOnlyList<Regex> Quiet);

    private sealed record Row(string Area, bool Always, bool InArea, IReadOnlyList<Regex> Paths, IReadOnlyList<LinePattern> Lines);

    private sealed record LinePattern(Regex Pattern, IReadOnlyList<Regex> Paths);

    private sealed record TableJson(Dictionary<string, AreaJson> Areas, Dictionary<string, RowJson> Rows, List<string>? LinesIgnored);

    private sealed record AreaJson(List<string> Paths, List<string>? Quiet);

    private sealed record RowJson(string Area, bool Always, bool InArea, List<string>? Paths, List<LineJson>? Lines);

    private sealed record LineJson(string Pattern, List<string>? Paths);
}
