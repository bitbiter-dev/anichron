namespace Anichron.Tools.Releasing;

/// <summary>A GitHub ruleset, as far as it can protect the release tags.</summary>
/// <param name="Target"><c>tag</c> or another kind of ref.</param>
/// <param name="Enforcement"><c>active</c>, or it does nothing.</param>
internal sealed record TagRuleset(string Target, string Enforcement)
{
    private const int adminRole = 5;

    private static RulesetRule[] Needed => [new("creation"), new("update"), new("deletion")];

    public RulesetConditions Conditions { get; init; } = new();

    public IReadOnlyList<RulesetRule> Rules { get; init; } = [];

    /// <summary>Who the rules don't hold for; GitHub shows them only to an admin.</summary>
    public IReadOnlyList<BypassActor> BypassActors { get; init; } = [];

    /// <summary>Whether it lets the repository's admins, and nobody else, create, move and delete <c>v*</c> tags.</summary>
    public bool ProtectsReleases
        => Target == "tag"
            && Enforcement == "active"
            && Conditions.RefName.Include.Contains("refs/tags/v*")
            && Conditions.RefName.Exclude.Count == 0
            && Needed.All(Rules.Contains)
            && BypassActors is [{ ActorId: adminRole, ActorType: "RepositoryRole" }];
}

/// <summary>What a ruleset holds for.</summary>
internal sealed record RulesetConditions
{
    public RefNames RefName { get; init; } = new();
}

/// <summary>The refs a ruleset names.</summary>
internal sealed record RefNames
{
    public IReadOnlyList<string> Include { get; init; } = [];

    public IReadOnlyList<string> Exclude { get; init; } = [];
}

/// <summary>A rule.</summary>
/// <param name="Type">Such as <c>creation</c>.</param>
internal sealed record RulesetRule(string Type);

/// <summary>Someone a ruleset's rules don't hold for.</summary>
/// <param name="ActorId">Its id, which some types lack.</param>
/// <param name="ActorType">Its type.</param>
internal sealed record BypassActor(long? ActorId, string ActorType);
