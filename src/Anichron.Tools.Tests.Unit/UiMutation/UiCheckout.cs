using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>A temporary checkout holding the UI's config, made-up source files and its reports.</summary>
internal sealed class UiCheckout : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("ui-checkout-");

    public UiCheckout(params string[] mutate)
    {
        Paths = new UiPaths(Path.GetFullPath(root.FullName));
        Config(mutate.Length > 0 ? mutate : Mutate);
    }

    /// <summary>The fixture's mutate list.</summary>
    public static string[] Mutate => ["src/**/*.ts", "src/app/router.tsx", "!src/**/*.test.ts", "!src/**/*.d.ts", "!src/i18n/locales/**"];

    public UiPaths Paths { get; }

    public BaselineFiles Reports => new(Paths.Reports);

    public void Dispose() => root.Delete(recursive: true);

    public void Config(IEnumerable<string> mutate)
        => Write("stryker.config.json", new JsonObject
        {
            ["mutate"] = new JsonArray([.. mutate.Select(entry => JsonValue.Create(entry))]),
            ["killerFirst"] = new JsonObject { ["hints"] = "reports/hints.json" },
        }.ToJsonString());

    /// <summary>The hinted killers a run left, or <c>&lt;missing&gt;</c>.</summary>
    public string Hints => Read("reports/hints.json");

    public string Write(string path, string content)
    {
        var file = Path.Combine(Paths.Ui, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        return file;
    }

    public string Read(string path)
    {
        var file = Path.Combine(Paths.Ui, path);
        return File.Exists(file) ? File.ReadAllText(file) : "<missing>";
    }

    public void Baseline(string report, string? commit = null, string? setup = null)
    {
        Write("reports/stryker-incremental.json", report);
        if (commit is not null)
            Write("reports/stryker-incremental.commit", $"{commit}\n");
        if (setup is not null)
            Write("reports/stryker-incremental.setup", $"{setup}\n");
    }

    public string Scratch(string name) => Path.Combine(Paths.Root, "scratch", name);
}
