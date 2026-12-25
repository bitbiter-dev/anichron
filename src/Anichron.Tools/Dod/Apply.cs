using Anichron.Tools.Done;

namespace Anichron.Tools.Dod;

/// <summary>
/// <c>scripts/dod.sh apply &lt;pr&gt;</c>: applies the rulings and current look of the owner's account to the PR's <c>## Done</c>. It marks DONE
/// each listed row a <c>## Ruling</c> comment names, citing its link, and decides the look row by the
/// latest <c>## Look</c>: DONE while its <c>Shown at</c> is an ancestor of HEAD and no change since (as
/// <see cref="Context"/> counts it) touches a path the row's <c>paths</c> match, else MISSING citing why. It writes the
/// body only when the block changed.
/// </summary>
/// <param name="git">The worktree.</param>
/// <param name="gitHub">GitHub.</param>
/// <param name="output">Where the result goes.</param>
internal sealed class Apply(IDodGit git, IDodGitHub gitHub, TextWriter output)
{
    public async Task<int> RunAsync(int number, CancellationToken ct)
    {
        var pr = await gitHub.PullRequestAsync(number, ct);
        var head = await Context.SameHeadAsync(git, pr, ct);
        var block = DoneBlock.Read(pr.Body) ?? throw new ToolStopException($"PR #{number}'s body has no ## Done section");
        var table = TriggerTable.Parse(await Definition.RequiredAsync(git, head, Definition.TriggersPath, ct));

        var rows = Verdicts.Ruled(block.Rows, Verdicts.Rulings(pr.Comments));
        rows = await Verdicts.LookedAsync(rows, pr.Comments, table, git, ct);

        if (!rows.SequenceEqual(block.Rows))
        {
            await gitHub.EditBodyAsync(number, DoneBlock.Replace(pr.Body, rows), ct);
            await output.WriteLineAsync($"updated PR #{number}'s ## Done".AsMemory(), ct);
        }

        var open = rows.Where(row => !row.IsDone).ToList();
        foreach (var row in open)
            await output.WriteLineAsync($"{row.Id} reads '{row.Verdict}', not DONE".AsMemory(), ct);
        return open.Count == 0 && rows.Count > 0 ? 0 : 1;
    }
}
