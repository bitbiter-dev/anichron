namespace Anichron.Tools.Terminal;

/// <summary>Colours what a person reads.</summary>
/// <param name="IsOn">Whether it colours; otherwise every text stays as it is.</param>
internal sealed record Ink(bool IsOn)
{
    /// <summary>Colours for a terminal, unless <c>NO_COLOR</c> is set.</summary>
    /// <param name="isTerminal">Whether a terminal shows the output.</param>
    /// <param name="environment">Reads an environment variable.</param>
    public static Ink For(bool isTerminal, Func<string, string?> environment) => new(isTerminal && string.IsNullOrEmpty(environment("NO_COLOR")));

    public string Error(string text) => Coloured(text, 31);

    public string Warning(string text) => Coloured(text, 33);

    public string Good(string text) => Coloured(text, 32);

    public string Strong(string text) => Coloured(text, 1);

    public string Dim(string text) => Coloured(text, 2);

    private string Coloured(string text, int colour) => IsOn ? $"\u001b[{colour}m{text}\u001b[0m" : text;
}
