namespace Anichron.Tools.Releasing;

/// <summary>A key of <c>.github/release-signers</c> that this machine can sign with.</summary>
/// <param name="Principal"><c>touch-id</c> or <c>hardware</c>.</param>
/// <param name="PublicKey">Its <c>.pub</c> file.</param>
internal sealed record SigningKey(string Principal, string PublicKey)
{
    private bool IsTouchId => Principal == "touch-id";

    /// <summary>Whether it is a security key of its own, which has to be plugged in.</summary>
    public bool NeedsPluggingIn => !IsTouchId;

    /// <summary>The <c>ssh-keygen</c> that signs with it: only macOS's own reaches the Touch ID key.</summary>
    public string Program => IsTouchId ? "/usr/bin/ssh-keygen" : "ssh-keygen";

    /// <summary>The variables that <c>ssh-keygen</c> needs.</summary>
    public Dictionary<string, string> Environment()
        => IsTouchId ? new Dictionary<string, string> { ["SSH_SK_PROVIDER"] = "/usr/lib/ssh-keychain.dylib" } : [];

    /// <summary>The listed keys whose <c>.pub</c> file is in <paramref name="folder"/>.</summary>
    /// <param name="signers">The text of <c>.github/release-signers</c>.</param>
    /// <param name="folder">The maintainer's <c>~/.ssh</c>.</param>
    public static IReadOnlyList<SigningKey> Find(string signers, string folder)
    {
        var principals = signers.Split('\n')
            .Where(line => !line.StartsWith('#'))
            .Select(Words)
            .Where(words => words.Length >= 4)
            .ToDictionary(words => (words[2], words[3]), words => words[0]);
        return Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "*.pub")
                .Order(StringComparer.Ordinal)
                .Select(file => (File: file, Words: Words(File.ReadAllText(file))))
                .Where(key => key.Words.Length >= 2 && principals.ContainsKey((key.Words[0], key.Words[1])))
                .Select(key => new SigningKey(principals[(key.Words[0], key.Words[1])], key.File))]
            : [];
    }

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
