namespace Anichron.Worker.Files;

internal static class OriginalPath
{
    /// <summary>The path a file has under its storage root.</summary>
    /// <param name="rootPath">The storage config's canonical root.</param>
    /// <param name="relativePath">The file's path under the root.</param>
    public static string Of(string rootPath, string relativePath) => $"{rootPath}/{relativePath}";

    /// <summary>Whether an opened file's real path is exactly the root joined with the relative path.</summary>
    /// <param name="rootPath">The storage config's canonical root.</param>
    /// <param name="relativePath">The path the file was opened by, under the root.</param>
    /// <param name="realPath">The real path of the opened file, every link resolved.</param>
    public static bool IsExactly(string rootPath, string relativePath, string? realPath)
        => string.Equals(realPath, Of(rootPath, relativePath), StringComparison.Ordinal);
}
