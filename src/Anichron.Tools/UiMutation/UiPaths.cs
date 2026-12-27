namespace Anichron.Tools.UiMutation;

/// <summary>The UI's paths in the checkout at <paramref name="Root"/>.</summary>
/// <param name="Root">The checkout's top level.</param>
internal sealed record UiPaths(string Root)
{
    public const string UiDirectory = "src/Anichron.UI";

    /// <summary>The UI's project name.</summary>
    public static string Project => Path.GetFileName(UiDirectory);

    public string Ui => Path.Combine(Root, UiDirectory);

    public string Config => Path.Combine(Ui, "stryker.config.json");

    public string Reports => Path.Combine(Ui, "reports");

    /// <summary><paramref name="path"/>, relative to the UI, made relative to the root.</summary>
    /// <param name="path">A path in the UI.</param>
    public static string InCheckout(string path) => $"{UiDirectory}/{path}";

    /// <summary><paramref name="path"/>, relative to the root, made relative to the UI.</summary>
    /// <param name="path">A path under <see cref="UiDirectory"/>.</param>
    public static string InUi(string path) => path.StartsWith($"{UiDirectory}/", StringComparison.Ordinal)
        ? path[(UiDirectory.Length + 1)..]
        : path;
}
