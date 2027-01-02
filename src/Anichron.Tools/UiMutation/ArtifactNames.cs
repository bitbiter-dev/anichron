namespace Anichron.Tools.UiMutation;

/// <summary>The names of the UI mutation artifacts, the one place they are spelled.</summary>
internal static class ArtifactNames
{
    /// <summary>Master's baseline.</summary>
    public const string Incremental = "ui-mutation-incremental";

    /// <summary>Master's red baseline.</summary>
    public const string Red = "ui-mutation-red";

    /// <summary>A split run's plan.</summary>
    public const string Plan = "ui-mutation-plan";

    /// <summary>A split run's shard, before its number.</summary>
    public const string Shard = "ui-mutation-shard-";

    /// <summary>A passing pull request run's file, by the tree it measured.</summary>
    /// <param name="tree">The tree.</param>
    public static string PullRequest(string tree) => $"ui-mutation-pr-{tree}";

    /// <summary>A pull request's runs.</summary>
    /// <param name="pr">The pull request.</param>
    public static string Run(int pr) => $"ui-mutation-run-{pr}";

    /// <summary>The names as <c>name=value</c> lines for <c>$GITHUB_OUTPUT</c>.</summary>
    /// <param name="tree">HEAD's tree.</param>
    /// <param name="pr">The pull request, or <c>null</c> for none.</param>
    public static IEnumerable<string> Lines(string tree, int? pr)
    {
        yield return $"incremental={Incremental}";
        yield return $"red={Red}";
        yield return $"pr={PullRequest(tree)}";
        yield return $"plan={Plan}";
        yield return $"shard={Shard}";
        if (pr is { } number)
            yield return $"run={Run(number)}";
    }
}
