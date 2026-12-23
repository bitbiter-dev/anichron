namespace Anichron.Worker.Files;

/// <summary>The only way the Worker opens a file under a storage config's root.</summary>
internal interface IOriginalFiles
{
    /// <summary>
    /// The file, or null when its real path is not exactly the root joined with the relative path. Throws as opening
    /// a file does when it is missing or unreadable.
    /// </summary>
    /// <param name="rootPath">The storage config's root.</param>
    /// <param name="relativePath">The file's path under the root.</param>
    OriginalFile? Open(string rootPath, string relativePath);
}

internal static class OriginalFilesExtensions
{
    /// <summary>Whether the file opens: false when it is refused or missing. Other errors throw.</summary>
    /// <param name="originals">Opens the file.</param>
    /// <param name="rootPath">The storage config's root.</param>
    /// <param name="relativePath">The file's path under the root.</param>
    public static bool Exists(this IOriginalFiles originals, string rootPath, string relativePath)
    {
        try
        {
            using var file = originals.Open(rootPath, relativePath);
            return file is not null;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
    }

    /// <summary>The file, or a <see cref="RefusedOriginalException"/> when it is refused.</summary>
    /// <param name="originals">Opens the file.</param>
    /// <param name="rootPath">The storage config's root.</param>
    /// <param name="relativePath">The file's path under the root.</param>
    /// <exception cref="RefusedOriginalException">The file is refused.</exception>
    public static OriginalFile OpenOrRefuse(this IOriginalFiles originals, string rootPath, string relativePath)
        => originals.Open(rootPath, relativePath) ?? throw new RefusedOriginalException(relativePath);
}
