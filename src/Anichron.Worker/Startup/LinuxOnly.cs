namespace Anichron.Worker.Startup;

/// <summary>Stops the Worker's start off Linux, whose file calls it opens originals with.</summary>
internal static class LinuxOnly
{
    /// <summary>Why the Worker does not start, or null on Linux.</summary>
    /// <param name="onLinux">Whether the process runs on Linux.</param>
    public static string? Refusal(bool onLinux)
        => onLinux
            ? null
            : "The Worker runs only on Linux: it opens originals with Linux's open flags, statx and /proc. "
                + "Run its image instead: docs/development.md, \"Build the images\".";
}
