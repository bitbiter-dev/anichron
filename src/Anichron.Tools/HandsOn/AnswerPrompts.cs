using Anichron.Tools.Terminal;

namespace Anichron.Tools.HandsOn;

/// <summary>An answer as it was typed.</summary>
/// <param name="Answer">The answer.</param>
/// <param name="Images">The images given with it.</param>
internal sealed record TypedAnswer(Answer Answer, IReadOnlyList<string> Images);

/// <summary>Reads one answer: the keys that give one, and what each asks for.</summary>
/// <param name="prompts">What it asks.</param>
/// <param name="home">The home folder a leading <c>~</c> of a dragged-in path stands for.</param>
internal sealed class AnswerPrompts(Prompts prompts, string home)
{
    public static Choice Skip => new('s', AnswerKinds.Skip);

    private static Choice Finding => new('f', AnswerKinds.Finding);

    private static Choice StillThere => new('f', AnswerKinds.Verifying(AnswerKinds.Finding));

    private static Choice SameAs => new('=', "same as");

    /// <summary>The keys that answer a check.</summary>
    /// <param name="check">The check.</param>
    /// <param name="others">The findings its answer may repeat.</param>
    public static IReadOnlyList<Choice> KeysOf(Check check, IReadOnlyList<Result> others)
        => check.Verifies is null
            ? [Choice.Enter(AnswerKinds.Ok), .. FindingKeys(others), Skip]
            : [Choice.Enter(AnswerKinds.Verifying(AnswerKinds.Ok)), StillThere, Skip];

    /// <summary>The keys that say something is wrong.</summary>
    /// <param name="others">The findings it may repeat.</param>
    public static IReadOnlyList<Choice> FindingKeys(IReadOnlyList<Result> others) => others.Count > 0 ? [Finding, SameAs] : [Finding];

    /// <summary>Asks for the answer <paramref name="choice"/> gives; <c>null</c> when Esc went back to the choice.</summary>
    /// <param name="choice">The key pressed.</param>
    /// <param name="draft">What was typed for it so far, and gains what is typed now.</param>
    /// <param name="others">The findings it may repeat.</param>
    /// <param name="ct">A signal.</param>
    public async Task<TypedAnswer?> AskAsync(Choice choice, Draft draft, IReadOnlyList<Result> others, CancellationToken ct)
    {
        var answer = new Answer(AnswerKinds.Ok);
        IReadOnlyList<string> images = [];
        IReadOnlyList<Func<Task<bool>>> steps = choice switch
        {
            _ when choice == Finding || choice == StillThere => [FindingAsync, ImagesAsync],
            _ when choice == SameAs => [SameAsAsync],
            _ when choice == Skip => [ReasonAsync],
            _ => [],
        };
        return await StepThroughAsync(steps) ? new TypedAnswer(answer, images) : null;

        async Task<bool> FindingAsync()
        {
            Line line;
            do
            {
                line = await prompts.EditAsync("What is wrong?", draft.Finding, ct);
                draft.Finding = line.Text;
            }
            while (!line.WentBack && string.IsNullOrWhiteSpace(line.Text));

            answer = new Answer(AnswerKinds.Finding) { Finding = line.Text.Trim() };
            return !line.WentBack;
        }

        async Task<bool> ImagesAsync()
        {
            (images, var left) = await prompts.FilesAsync(
                "Images (drag them in, Enter when done; they move beside the report)?", draft.Images, home, ct);
            if (left is null)
                return true;
            draft.Images = left;
            return false;
        }

        async Task<bool> SameAsAsync()
        {
            await prompts.SayAsync(string.Concat(others.Select(finding => $"  {Result.NameOf(finding.Number!.Value)} {finding.Finding}\n")));
            while (await prompts.LineAsync("Same as which finding (its number)?", ct) is { } line)
            {
                if (others.FirstOrDefault(finding => finding.IsNamed(line) || finding.Number == Prompts.NumberOf(line)) is { } same)
                {
                    answer = new Answer(AnswerKinds.Finding) { SameAs = same.Number };
                    return true;
                }
            }

            return false;
        }

        async Task<bool> ReasonAsync()
        {
            var line = await prompts.EditAsync("Why (optional)?", draft.Reason, ct);
            draft.Reason = line.Text;
            answer = new Answer(AnswerKinds.Skip) { Reason = line.Text.Length == 0 ? null : line.Text };
            return !line.WentBack;
        }
    }

    /// <summary>Takes the steps in turn, and the one before again when a step is left; <c>false</c> when the first is.</summary>
    /// <param name="steps">The steps, each <c>false</c> when Esc left it.</param>
    private async Task<bool> StepThroughAsync(IReadOnlyList<Func<Task<bool>>> steps)
    {
        if (steps.Count > 0)
            await prompts.SayAsync("  Esc goes back; what you typed stays\n");
        var step = 0;
        while (step >= 0 && step < steps.Count)
            step += await steps[step]() ? 1 : -1;
        return step >= 0;
    }
}
