using Anichron.Tools.Processes;

namespace Anichron.Tools.NextWork;

internal static class NextWorkCommand
{
    private const string usage = "usage: scripts/next-work.sh [--release <label>]... [--milestone <title>]... [--table <name>]...";
    private static string[] Tables => ["ready", "design", "grilling", "human", "no-release", "ideas", "noted"];

    /// <summary>Prints the report, filtered by <paramref name="arguments"/>.</summary>
    /// <param name="arguments">The flags <c>scripts/next-work.sh</c> takes.</param>
    /// <param name="runner">Runs <c>gh</c>, <c>git</c> and the label scripts.</param>
    /// <param name="root">The checkout's root.</param>
    /// <param name="output">Where the report goes.</param>
    /// <param name="ct">A signal.</param>
    public static async Task<int> RunAsync(
        IReadOnlyList<string> arguments, IProcessRunner runner, string root, TextWriter output, CancellationToken ct)
    {
        var filters = Parse(arguments);
        var snapshot = await new GitHubSnapshot(runner, root).ReadAsync(ct);
        await output.WriteAsync(Report.Render(snapshot, filters).AsMemory(), ct);
        return 0;
    }

    private static Filters Parse(IReadOnlyList<string> arguments)
    {
        List<string> releases = [], milestones = [], wanted = [];
        for (var i = 0; i < arguments.Count; i += 2)
        {
            var list = arguments[i] switch
            {
                "--release" => releases,
                "--milestone" => milestones,
                "--table" => wanted,
                var other => throw Usage($"unknown option: {other}"),
            };
            var value = i + 1 < arguments.Count ? arguments[i + 1] : throw Usage($"{arguments[i]} needs a value");
            if (list == wanted && !Tables.Contains(value))
                throw Usage($"unknown table: {value}");
            list.Add(value);
        }

        return new Filters(releases, milestones, wanted);
    }

    private static ToolStopException Usage(string error) => new($"{error}\n{usage}", 2);
}
