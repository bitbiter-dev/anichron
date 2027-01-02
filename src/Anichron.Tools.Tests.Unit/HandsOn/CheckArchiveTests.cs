using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class CheckArchiveTests
{
    private readonly FakeHandsOnGit git = new();
    private readonly CheckArchive archive;

    public CheckArchiveTests() => archive = new CheckArchive(git);

    private Task<ArchivedChecks?> AtAsync(string revision) => archive.AtAsync(revision, TestContext.Current.CancellationToken);

    [Fact]
    public async Task ACommit_IsReadOnce_UnderWhateverNamedItFirst()
    {
        git.Checks["origin/master"] = HandsOnFixture.Files().AtCommit("c1");

        var named = await AtAsync("origin/master");

        named!.Commit.Should().Be("c1");
        named.Checklist!.Find("home.a")!.Refs.Should().Equal("#2", "#3");
        (await AtAsync("c1")).Should().BeSameAs(named);
        git.Calls.Should().Equal("checks origin/master");
    }

    [Fact]
    public async Task ACommitGitLacks_IsLookedUpAgain()
    {
        (await AtAsync("c1")).Should().BeNull();
        git.Checks["c1"] = HandsOnFixture.Files().AtCommit("c1");

        (await AtAsync("c1")).Should().NotBeNull();
    }

    [Fact]
    public async Task ACommit_MayNameCommandsAndCasesTheTestbedNoLongerHas()
    {
        var files = HandsOnFixture.Files();
        files.Areas["home"]!["setup"] = new JsonArray(new JsonArray("gone", "mira"));
        files.StepsOf("home").Add(HandsOnFixture.Step("home.new", "Open `gone`."));
        git.Checks["c1"] = files.AtCommit("c1");

        (await AtAsync("c1"))!.Checklist!.Find("home.new")!.Cases.Should().Equal("gone");
    }

    [Fact]
    public async Task AnAreaFileThatCannotBeParsed_IsNamed()
    {
        var files = HandsOnFixture.Files().AtCommit("c1");
        git.Checks["c1"] = files with { Areas = new Dictionary<string, string>(files.Areas) { ["home"] = "{" } };

        (await AtAsync("c1"))!.Problem.Should().StartWith("areas/home.json cannot be read: ");
    }

    [Theory]
    [InlineData("""[["fast", 1]]""")]
    [InlineData("[[]]")]
    public async Task ACommitWhoseCommandsHaveAnotherForm_CannotBeRead(string setup)
    {
        var files = HandsOnFixture.Files();
        files.Areas["home"]!["setup"] = JsonNode.Parse(setup);
        git.Checks["c1"] = files.AtCommit("c1");

        var checks = await AtAsync("c1");

        checks!.Checklist.Should().BeNull();
        checks.Problem.Should().StartWith("area home: ").And.EndWith(" is not a command a step may run ()");
    }
}
