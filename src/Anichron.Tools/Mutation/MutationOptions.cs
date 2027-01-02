namespace Anichron.Tools.Mutation;

/// <summary>What <c>scripts/mutation-changed.sh</c> does with its plan.</summary>
internal enum MutationMode
{
    /// <summary>Runs Stryker.</summary>
    Run = 0,

    /// <summary>Prints the Stryker arguments (<c>--print</c>).</summary>
    Print = 1,

    /// <summary>Prints CI's plan as JSON (<c>--matrix</c>).</summary>
    Matrix = 2,
}

/// <summary>The arguments of <c>scripts/mutation-changed.sh</c>.</summary>
/// <param name="Base">The ref the merge-base is taken with.</param>
/// <param name="Mode">What it does with the plan.</param>
/// <param name="All">Every target project, whole, the weekly-only ones included.</param>
/// <param name="Explicit">Source files passed by hand, relative to <c>src/</c>.</param>
/// <param name="Retest">Only what an earlier run left undetected and what changed since it (<see cref="MutationRetest"/>).</param>
/// <param name="Weekly">Every weekly-only project, whole, and nothing else.</param>
internal sealed record MutationOptions(string Base, MutationMode Mode, bool All, IReadOnlyList<string> Explicit, bool Retest = false, bool Weekly = false)
{
    /// <summary>Where every project lives, as a prefix of a path from the top level.</summary>
    public const string Src = "src/";

    /// <summary><paramref name="path"/> relative to <c>src/</c>, if it is under it.</summary>
    /// <param name="path">From the top level, or already relative to <c>src/</c>.</param>
    public static string InSrc(string path) => path.StartsWith(Src, StringComparison.Ordinal) ? path[Src.Length..] : path;

    /// <summary>The refusal of a <see cref="Base"/> that shares no commit with HEAD.</summary>
    public ToolStopException NoMergeBase => new($"cannot find a merge-base with '{Base}'; fetch it or pass --base <ref>", 2);

    public static MutationOptions Parse(IReadOnlyList<string> arguments)
    {
        var options = new MutationOptions("origin/master", MutationMode.Run, All: false, []);
        var files = new List<string>();
        var rest = new Queue<string>(arguments);
        while (rest.TryDequeue(out var argument))
        {
            switch (argument)
            {
                case "--base":
                    options = rest.TryDequeue(out var baseRef)
                        ? options with { Base = baseRef }
                        : throw new ToolStopException("--base needs a ref", 2);
                    break;
                case "--print":
                    options = WithMode(options, MutationMode.Print);
                    break;
                case "--matrix":
                    options = WithMode(options, MutationMode.Matrix);
                    break;
                case "--all":
                    options = options with { All = true };
                    break;
                case "--weekly":
                    options = options with { Weekly = true };
                    break;
                case "--retest":
                    options = options with { Retest = true };
                    break;
                case ['-', ..]:
                    throw new ToolStopException($"unknown option: {argument}", 2);
                default:
                    files.Add(InSrc(argument));
                    break;
            }
        }

        var alone = !options.All && options.Mode == MutationMode.Run && files.Count == 0;
        if (options.Retest && (options.Weekly || !alone))
            throw new ToolStopException("--retest takes only --base", 2);
        return options.Weekly && !alone
            ? throw new ToolStopException("--weekly takes only --base", 2)
            : options with { Explicit = files };
    }

    private static MutationOptions WithMode(MutationOptions options, MutationMode mode)
        => options.Mode == MutationMode.Run || options.Mode == mode
            ? options with { Mode = mode }
            : throw new ToolStopException("--print and --matrix exclude each other", 2);
}
