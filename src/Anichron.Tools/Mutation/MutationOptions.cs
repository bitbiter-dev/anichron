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
/// <param name="All">Every target project, whole.</param>
/// <param name="Explicit">Source files passed by hand, relative to <c>src/</c>.</param>
internal sealed record MutationOptions(string Base, MutationMode Mode, bool All, IReadOnlyList<string> Explicit)
{
    /// <summary>Where every project lives, as a prefix of a path from the top level.</summary>
    public const string Src = "src/";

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
                        : throw new MutationStopException("--base needs a ref", 2);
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
                case ['-', ..]:
                    throw new MutationStopException($"unknown option: {argument}", 2);
                default:
                    files.Add(argument.StartsWith(Src, StringComparison.Ordinal) ? argument[Src.Length..] : argument);
                    break;
            }
        }

        return options with { Explicit = files };
    }

    private static MutationOptions WithMode(MutationOptions options, MutationMode mode)
        => options.Mode == MutationMode.Run || options.Mode == mode
            ? options with { Mode = mode }
            : throw new MutationStopException("--print and --matrix exclude each other", 2);
}
