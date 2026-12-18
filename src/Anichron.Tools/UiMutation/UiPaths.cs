namespace Anichron.Tools.UiMutation;

/// <summary>The UI's paths in the checkout at <paramref name="Root"/>.</summary>
/// <param name="Root">The checkout's top level.</param>
internal sealed record UiPaths(string Root)
{
    public const string UiDirectory = "src/Anichron.UI";

    /// <summary>The measurement setup: the files whose change can change a mutant's result, relative to the root.</summary>
    public static IReadOnlyList<string> Setup
        => [
            $"{UiDirectory}/stryker.config.json",
            $"{UiDirectory}/vite.config.ts",
            $"{UiDirectory}/package.json",
            $"{UiDirectory}/pnpm-lock.yaml",
        ];

    public string Ui => Path.Combine(Root, UiDirectory);

    public string Config => Path.Combine(Ui, "stryker.config.json");

    public string Reports => Path.Combine(Ui, "reports");

    /// <summary><paramref name="path"/>, relative to the root, made relative to the UI.</summary>
    /// <param name="path">A path under <see cref="UiDirectory"/>.</param>
    public static string InUi(string path) => path.StartsWith($"{UiDirectory}/", StringComparison.Ordinal)
        ? path[(UiDirectory.Length + 1)..]
        : path;
}
