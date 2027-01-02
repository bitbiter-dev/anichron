using Anichron.Tools.Processes;
using System.ComponentModel;

namespace Anichron.Tools.Slots;

/// <summary>What the clone's own mutation runner says about its machine (<c>scripts/slots.sh</c>).</summary>
/// <param name="runner">Starts the program.</param>
/// <param name="program">The program that <see cref="Setting"/> names.</param>
/// <param name="directory">Where it runs.</param>
/// <param name="clock">Every wait.</param>
internal sealed class RunnerStatus(IProcessRunner runner, string program, string directory, TimeProvider clock)
{
    /// <summary>The git setting that names the program.</summary>
    public const string Setting = "anichron.remoteStatus";

    /// <summary>The last answer, a part for each line.</summary>
    public IReadOnlyList<string> Says { get; private set; } = ["asking for its status"];

    /// <summary>How long an answer may take.</summary>
    private static TimeSpan Limit => TimeSpan.FromSeconds(15);

    /// <summary>The time between an answer and the next question: each one may reach for another machine.</summary>
    private static TimeSpan Again => TimeSpan.FromSeconds(30);

    /// <summary>Asks once.</summary>
    /// <param name="ct">A signal; it ends the program.</param>
    public async Task AskAsync(CancellationToken ct) => Says = await AnswerAsync(ct);

    /// <summary>Asks again and again until <paramref name="ct"/> ends it.</summary>
    /// <param name="ct">A signal.</param>
    public async Task FollowAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await AskAsync(ct);
            await Task.Delay(Again, clock, ct);
        }
    }

    private async Task<IReadOnlyList<string>> AnswerAsync(CancellationToken ct)
    {
        using var limit = new CancellationTokenSource(Limit, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, limit.Token);
        try
        {
            var result = await runner.RunAsync(program, ["status"], directory, either.Token);
            return result.ExitCode == 0 ? result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries) : Unknown;
        }
        catch (Exception e) when (e is Win32Exception || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return Unknown;
        }
    }

    private static string[] Unknown => ["status unknown"];
}
