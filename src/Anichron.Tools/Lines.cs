namespace Anichron.Tools;

internal static class Lines
{
    /// <summary>Writes each of <paramref name="lines"/> to <paramref name="writer"/>, and returns exit code 0.</summary>
    /// <param name="writer">Where the lines go.</param>
    /// <param name="lines">The lines.</param>
    public static async Task<int> WriteAsync(TextWriter writer, params IEnumerable<string> lines)
    {
        foreach (var line in lines)
            await writer.WriteLineAsync(line);
        return 0;
    }
}
