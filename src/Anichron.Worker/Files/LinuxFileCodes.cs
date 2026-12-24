namespace Anichron.Worker.Files;

/// <summary>What the numbers Linux's file calls return mean.</summary>
internal static class LinuxFileCodes
{
    private const int typeMask = 0xF000;
    private const int regularFile = 0x8000;

    /// <summary>Whether a file's mode names a regular file.</summary>
    /// <param name="mode">The mode <c>statx</c> read.</param>
    public static bool IsRegularFile(int mode) => (mode & typeMask) == regularFile;

    /// <summary>Whether an error says the file system has no space left (<c>ENOSPC</c>) or the quota is reached (<c>EDQUOT</c>).</summary>
    /// <param name="error">The <c>errno</c>, which .NET's <see cref="IOException"/> carries as its <see cref="Exception.HResult"/>.</param>
    public static bool IsOutOfSpace(int error) => error is 28 or 122;

    /// <summary>The exception .NET throws for a failed open of a path.</summary>
    /// <param name="error">The open's <c>errno</c>.</param>
    /// <param name="path">The path opened.</param>
    /// <param name="message">The system's text for the error.</param>
    public static Exception ErrorOf(int error, string path, string message) => error switch
    {
        2 => new FileNotFoundException($"Could not find file '{path}'.", path),
        20 => new DirectoryNotFoundException($"Could not find a part of the path '{path}'."),
        1 or 13 => new UnauthorizedAccessException($"Access to the path '{path}' is denied."),
        _ => new IOException($"{message}: '{path}'", error),
    };
}
