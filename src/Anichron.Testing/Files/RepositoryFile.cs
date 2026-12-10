namespace Anichron.Testing.Files;

public static class RepositoryFile
{
    /// <summary>The full path of a file committed to the repository, found from the test's build output upwards.</summary>
    /// <param name="relativePath">The file's path from the repository root, with forward slashes.</param>
    /// <exception cref="FileNotFoundException">No directory above the build output holds the file.</exception>
    public static string Find(string relativePath)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException($"{relativePath} was not found above {AppContext.BaseDirectory}.");
    }
}
