using System.Globalization;

namespace Anichron.Tools.Dod;

/// <summary>The <c>dod</c> tool (<c>scripts/dod.sh</c>): <c>context &lt;pr&gt;</c>, <c>apply &lt;pr&gt;</c> or <c>check</c>.</summary>
/// <param name="git">The worktree.</param>
/// <param name="gitHub">GitHub.</param>
/// <param name="output">Standard output.</param>
/// <param name="log">Where a refusal goes.</param>
internal sealed class DodTool(IDodGit git, IDodGitHub gitHub, TextWriter output, TextWriter log)
{
    private const string usage = "usage: scripts/dod.sh context <pr> | apply <pr> | check";

    public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        try
        {
            return arguments switch
            {
                ["context", var pr] => await new Context(git, gitHub, output).RunAsync(Number(pr), ct),
                ["apply", var pr] => await new Apply(git, gitHub, output).RunAsync(Number(pr), ct),
                ["check"] => await new Check(git, output).RunAsync(ct),
                _ => throw new DodStopException(usage, 2),
            };
        }
        catch (DodStopException stop)
        {
            await log.WriteLineAsync($"dod: {stop.Message}".AsMemory(), CancellationToken.None);
            return stop.ExitCode;
        }
    }

    private static int Number(string pr)
        => pr.All(char.IsAsciiDigit) && int.TryParse(pr, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : throw new DodStopException(usage, 2);
}
