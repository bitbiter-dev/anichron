namespace Anichron.Tools.Reports;

/// <summary>The <c>mutation-report</c> tool, <see cref="MutationReportCommand"/>.</summary>
internal static class MutationReportTool
{
    /// <summary>Runs the tool in the checkout it was started in.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => new MutationReportCommand(new CheckoutPort(new GitCli(seams.Runner, seams.WorkingDirectory, seams.Log)), seams.Output, seams.Log).RunAsync(arguments, ct);
}
