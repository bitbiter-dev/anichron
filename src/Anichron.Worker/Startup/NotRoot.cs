namespace Anichron.Worker.Startup;

/// <summary>Stops the Worker's start as uid 0, which the operator can set as the user it runs as (ADR 0032).</summary>
internal static class NotRoot
{
    /// <summary>Why the Worker does not start, or null as any other user.</summary>
    /// <param name="userId">The uid the process runs as.</param>
    public static string? Refusal(uint userId)
        => userId == 0
            ? "The Worker does not run as root, uid 0. Set WORKER_RUN_AS in src/.env to a uid:gid pair that may read the "
                + "originals, or leave it empty for the image's own user: docs/self-hosting.md, \"Storage\"."
            : null;
}
