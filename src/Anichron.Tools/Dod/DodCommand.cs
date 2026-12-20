using System.Globalization;

namespace Anichron.Tools.Dod;

/// <summary>The <c>dod</c> tool (<c>scripts/dod.sh</c>): <c>context &lt;pr&gt;</c>, <c>apply &lt;pr&gt;</c> or <c>check</c>.</summary>
/// <param name="git">The worktree.</param>
/// <param name="gitHub">GitHub.</param>
/// <param name="output">Standard output.</param>
internal sealed class DodCommand(IDodGit git, IDodGitHub gitHub, TextWriter output)
{
    private const string usage = "usage: scripts/dod.sh context <pr> | apply <pr> | check";

    public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        return arguments switch
        {
            ["context", var pr] => await new Context(git, gitHub, output).RunAsync(Number(pr), ct),
            ["apply", var pr] => await new Apply(git, gitHub, output).RunAsync(Number(pr), ct),
            ["check"] => await new Check(git, output).RunAsync(ct),
            _ => throw new ToolStopException(usage, 2),
        };
    }

    private static int Number(string pr)
        => int.TryParse(pr, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : throw new ToolStopException(usage, 2);
}
