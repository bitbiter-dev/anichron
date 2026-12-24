using Anichron.Tools.Releasing;

namespace Anichron.Tools.Tests.Unit.Releasing;

public sealed class TagRulesetTests
{
    private static readonly BypassActor Admin = new(5, "RepositoryRole");

    private static TagRuleset Protection => FakeRepository.Protection;

    [Fact]
    public void TheReleaseRuleset_Protects() => Protection.ProtectsReleases.Should().BeTrue();

    public static TheoryData<string> Weaker => ["branch", "disabled", "other tags", "nothing named", "an exclusion", "no creation", "no update", "no deletion", "no bypass", "another role", "a team", "two actors"];

    [Theory]
    [MemberData(nameof(Weaker))]
    public void AWeakerOne_DoesNot(string weakness)
    {
        var ruleset = weakness switch
        {
            "branch" => Protection with { Target = "branch" },
            "disabled" => Protection with { Enforcement = "disabled" },
            "other tags" => Protection with { Conditions = Named(["refs/tags/w*"], []) },
            "nothing named" => Protection with { Conditions = new RulesetConditions() },
            "an exclusion" => Protection with { Conditions = Named(["refs/tags/v*"], ["refs/tags/v1*"]) },
            "no creation" => Without("creation"),
            "no update" => Without("update"),
            "no deletion" => Without("deletion"),
            "no bypass" => Protection with { BypassActors = [] },
            "another role" => Protection with { BypassActors = [new BypassActor(4, "RepositoryRole")] },
            "a team" => Protection with { BypassActors = [new BypassActor(5, "Team")] },
            _ => Protection with { BypassActors = [Admin, new BypassActor(null, "DeployKey")] },
        };

        ruleset.ProtectsReleases.Should().BeFalse();
    }

    private static RulesetConditions Named(string[] include, string[] exclude)
        => new() { RefName = new RefNames { Include = include, Exclude = exclude } };

    private static TagRuleset Without(string rule) => Protection with { Rules = [.. Protection.Rules.Where(kept => kept.Type != rule)] };
}
