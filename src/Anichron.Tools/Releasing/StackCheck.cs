using Anichron.Tools.Terminal;

namespace Anichron.Tools.Releasing;

/// <summary>The maintainer's look at the images in the throwaway stack, which is removed on every way out.</summary>
/// <param name="prompts">What it asks.</param>
/// <param name="seams">What it runs.</param>
internal sealed class StackCheck(Prompts prompts, ReleaseSeams seams)
{
    /// <summary>Starts the stack and returns what the maintainer saw.</summary>
    /// <param name="images">The images.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="QuitException">The maintainer stopped; nothing was decided.</exception>
    public async Task<StackResult> RunAsync(PublishedImages images, CancellationToken ct)
    {
        try
        {
            var problem = await StartedAsync(images.Tag, ct) ? await LookAsync(ct) : await ProblemAsync(ct);
            return new StackResult(seams.Clock.GetUtcNow(), problem, images.Digests);
        }
        finally
        {
            await prompts.SayAsync(await seams.Scripts.StopStackAsync(CancellationToken.None)
                ? "The stack is gone.\n"
                : "The stack is still there: run scripts/release-stack.sh stop.\n");
        }
    }

    private async Task<bool> StartedAsync(string imageTag, CancellationToken ct)
    {
        await prompts.SayAsync($"Starting the images at {imageTag}, as a self-hoster runs them:\n");
        while (!await seams.Scripts.StartStackAsync(imageTag, ct))
        {
            if (!(await prompts.ChooseAsync("The stack didn't start. ", [Choice.Enter("try again"), new Choice('f', "fail the release"), Choice.Stop], ct)).IsEnter)
                return false;
        }

        return true;
    }

    private async Task<string?> LookAsync(CancellationToken ct)
    {
        await prompts.SayAsync(
            "Sign in there and set a new password. Its photos were taken in June: open a June day from the recent days, then a photo.\n"
            + "If Safari doesn't stay signed in on http://localhost, use Chrome or Firefox.\n");
        var answer = await prompts.ChooseAsync("Does it work? ", [new Choice('y', "yes"), new Choice('n', "no, fail the release"), Choice.Stop], ct);
        return answer.Key == 'y' ? null : await ProblemAsync(ct);
    }

    private Task<string> ProblemAsync(CancellationToken ct)
        => prompts.AskAsync("What is wrong? It is public, in the release's issue:", ct);
}
