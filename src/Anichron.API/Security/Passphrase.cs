using System.Security.Cryptography;

namespace Anichron.API.Security;

public static class Passphrase
{
    private const string wordsResource = "Anichron.API.Security.PassphraseWords.txt";

    public static string Generate() => string.Join('-', RandomNumberGenerator.GetItems(Words(), 3));

    internal static string[] Words()
    {
        using var stream = typeof(Passphrase).Assembly.GetManifestResourceStream(wordsResource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
}
