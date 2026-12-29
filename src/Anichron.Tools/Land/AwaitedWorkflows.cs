namespace Anichron.Tools.Land;

/// <summary>The workflows and jobs of <c>.github/workflows/</c> a landing waits on, by name.</summary>
internal static class AwaitedWorkflows
{
    /// <summary>The CI workflow, and the job whose run, not skipped, makes a run of it a ready one.</summary>
    public static (string Workflow, string RootJob) Ci => ("ci.yml", "Changes");

    /// <summary>The CodeQL workflow, and the job whose run, not skipped, makes a run of it a ready one.</summary>
    public static (string Workflow, string RootJob) CodeQl => ("codeql.yml", "Analyze (C#)");

    /// <summary>What the names of the mutation jobs start with, in either area: a failed one lets its run finish, so one round shows every survivor.</summary>
    public static IReadOnlyList<string> MutationJobs => ["Mutation", "UI mutation"];

    /// <summary>The CI jobs that report without gating.</summary>
    public static IReadOnlyList<string> NotGatingJobs => ["Schema diagram"];

    /// <summary>The CI job that fails in a run a newer one replaced too, just before that run ends.</summary>
    public static string GateJob => "CI gate";

    /// <summary>Whether a failed <paramref name="job"/> stops the landing before its run ends.</summary>
    /// <param name="job">The job's name.</param>
    public static bool StopsTheLanding(string job)
        => job != GateJob && !NotGatingJobs.Contains(job) && !MutationJobs.Any(name => job.StartsWith(name, StringComparison.Ordinal));

    /// <summary>What the tool's own lines call <paramref name="workflow"/>.</summary>
    /// <param name="workflow">The workflow file name.</param>
    public static string ShortName(string workflow) => Path.GetFileNameWithoutExtension(workflow);
}
