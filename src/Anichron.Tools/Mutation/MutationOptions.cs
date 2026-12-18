namespace Anichron.Tools.Mutation;

/// <summary>The arguments of <c>scripts/mutation-changed.sh</c>, as its header describes them.</summary>
/// <param name="Base">The ref the merge-base is taken with.</param>
/// <param name="Print">Prints the Stryker arguments instead of running them.</param>
/// <param name="Matrix">Prints CI's plan instead of running it.</param>
/// <param name="All">Every target project, whole.</param>
/// <param name="Explicit">Source files passed by hand, relative to <c>src/</c>.</param>
internal sealed record MutationOptions(string Base, bool Print, bool Matrix, bool All, IReadOnlyList<string> Explicit)
{
    private const string src = "src/";

    /// <summary>Reads <paramref name="arguments"/>.</summary>
    /// <param name="arguments">The script's arguments.</param>
    /// <exception cref="MutationStopException">A usage error.</exception>
    public static MutationOptions Parse(IReadOnlyList<string> arguments)
    {
        var options = new MutationOptions("origin/master", Print: false, Matrix: false, All: false, []);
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
                    options = options with { Print = true };
                    break;
                case "--matrix":
                    options = options with { Matrix = true };
                    break;
                case "--all":
                    options = options with { All = true };
                    break;
                case ['-', ..]:
                    throw new MutationStopException($"unknown option: {argument}", 2);
                default:
                    files.Add(argument.StartsWith(src, StringComparison.Ordinal) ? argument[src.Length..] : argument);
                    break;
            }
        }

        return options with { Explicit = files };
    }
}
