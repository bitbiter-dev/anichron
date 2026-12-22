namespace Anichron.Worker.Files;

internal static class OriginalPath
{
    /// <summary>Whether an opened file's real path is exactly the root joined with the relative path.</summary>
    /// <param name="rootPath">The storage config's canonical root.</param>
    /// <param name="relativePath">The path the file was opened by, under the root.</param>
    /// <param name="realPath">The real path of the opened file, every link resolved.</param>
    public static bool IsExactly(string rootPath, string relativePath, string? realPath)
        => string.Equals(realPath, $"{rootPath}/{relativePath}", StringComparison.Ordinal);
}
