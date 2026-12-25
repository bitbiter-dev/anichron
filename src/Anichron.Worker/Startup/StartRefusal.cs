namespace Anichron.Worker.Startup;

/// <summary>What stops the Worker before it builds its host.</summary>
internal static class StartRefusal
{
    /// <summary>Why the Worker does not start, or null when it may. The uid is read only on Linux.</summary>
    /// <param name="onLinux">Whether the process runs on Linux.</param>
    /// <param name="processUserId">The uid the process runs as.</param>
    public static string? For(bool onLinux, ProcessUserId processUserId)
        => LinuxOnly.Refusal(onLinux) ?? NotRoot.Refusal(processUserId());
}
