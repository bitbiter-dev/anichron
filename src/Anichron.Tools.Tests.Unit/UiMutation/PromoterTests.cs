using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>A master push: HEAD's parent <c>first</c> is where master's baseline was measured.</summary>
public sealed class PromoterTests : IDisposable
{
    private readonly UiCheckout checkout = new();
    private readonly FakeRepository repository;
    private readonly FakeActions actions = new();
    private readonly StringWriter output = new();
    private readonly StringWriter log = new();
    private readonly Promoter promoter;

    public PromoterTests()
    {
        repository = new FakeRepository(checkout.Paths.Root);
        repository.Commit("first");
        repository.Fingerprints["first"] = "fingerprint-head";
        var setup = new MeasurementSetup(repository, CancellationToken.None);
        promoter = new Promoter(repository, actions, new Seeder(repository, actions, setup, checkout.Paths, CancellationToken.None), setup, checkout.Paths, CancellationToken.None);
    }

    public void Dispose()
    {
        output.Dispose();
        log.Dispose();
        checkout.Dispose();
    }

    private static string Name => ArtifactNames.PullRequest("tree");

    private string Reason => log.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)[^1];

    private void PullRequestArtifact(string report, string? setup = "fingerprint-head")
    {
        var artifact = actions.Add(Name, new ArtifactRun(600, "topic", "x"), null);
        actions.Contents[artifact.Id] = (report, null, setup);
    }

    private void UiChanged() => repository.Differences.Add(("first", "HEAD", UiPaths.UiDirectory));

    private async Task<string> PromoteAsync()
    {
        await promoter.PromoteAsync(output, log);
        return output.ToString().ReplaceLineEndings("\n");
    }

    [Fact]
    public async Task ThePullRequestsArtifactForTheTree_IsPromoted()
    {
        PullRequestArtifact(/*lang=json,strict*/ "{\"from\":\"pr\"}");
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");
        UiChanged();
        checkout.Baseline("{}", commit: "kept", setup: "kept");

        (await PromoteAsync()).Should().Be("baseline=promoted\nfull=false\nmeasure=false\n");

        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"pr\"}");
        checkout.Reports.Commit.Should().Be("kept");
        Reason.Should().Be($"promoted the pull request's artifact {Name}");
        actions.Downloads.Should().ContainSingle();
    }

    [Fact]
    public async Task APullRequestArtifactMeasuredUnderAnotherSetup_FallsBackToMasters()
    {
        PullRequestArtifact(/*lang=json,strict*/ "{\"from\":\"pr\"}", setup: "0000000000000000000000000000000000000000");
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");
        UiChanged();

        (await PromoteAsync()).Should().Be("commit=first\nbaseline=stale\nfull=false\nmeasure=true\n");

        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"master\"}");
        log.ToString().Should().StartWith($"the pull request's artifact {Name} was measured under another setup");
        Reason.Should().Be($"no usable {Name}; master's baseline at first is behind the UI files");
    }

    [Fact]
    public async Task APullRequestArtifactThatNamesNoSetup_FallsBackToMasters()
    {
        PullRequestArtifact(/*lang=json,strict*/ "{\"from\":\"pr\"}", setup: null);
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");

        (await PromoteAsync()).Should().Be("baseline=carried\nfull=false\nmeasure=false\n");

        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"master\"}");
        Reason.Should().Be($"no usable {Name}; master's baseline at first has the same UI files");
    }

    [Fact]
    public async Task APullRequestArtifactThatCannotBeFetched_SaysSo()
    {
        actions.Add(Name, new ArtifactRun(600, "topic", "x"), null);
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");
        UiChanged();

        (await PromoteAsync()).Should().Be("commit=first\nbaseline=stale\nfull=false\nmeasure=true\n");

        log.ToString().Should().StartWith($"cannot fetch the pull request's artifact {Name}");
    }

    [Fact]
    public async Task AnExpiredPullRequestArtifact_FallsBackToMastersSilently()
    {
        actions.Add(Name, new ArtifactRun(600, "topic", "x"), null, expired: true);
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");
        UiChanged();

        (await PromoteAsync()).Should().Be("commit=first\nbaseline=stale\nfull=false\nmeasure=true\n");

        log.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Should().ContainSingle();
    }

    [Fact]
    public async Task APullRequestListingThatFails_FallsBackToMasters()
    {
        actions.FailingListings.Add(Name);
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");

        (await PromoteAsync()).Should().Be("baseline=carried\nfull=false\nmeasure=false\n");
    }

    [Fact]
    public async Task MastersBaselineBehindTheUiFiles_IsStaleWithItsCommit()
    {
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");
        UiChanged();

        (await PromoteAsync()).Should().Be("commit=first\nbaseline=stale\nfull=false\nmeasure=true\n");

        checkout.Reports.Commit.Should().Be("first");
    }

    [Fact]
    public async Task APushThatChangedTheSetup_IsReMeasuredNotPromoted()
    {
        repository.Fingerprints["HEAD^"] = "fingerprint-parent";
        PullRequestArtifact(/*lang=json,strict*/ "{\"from\":\"pr\"}");
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");

        (await PromoteAsync()).Should().Be("baseline=remeasure\nfull=true\nmeasure=false\n");

        checkout.Reports.Exists.Should().BeFalse();
        actions.Downloads.Should().BeEmpty();
        Reason.Should().Be("the push changed the measurement setup; a full run re-measures every mutant");
    }

    [Fact]
    public async Task AFirstCommit_ComparesNoParent()
    {
        repository.HasParent = false;
        repository.Fingerprints["HEAD^"] = "fingerprint-parent";
        actions.Master("first", "{}");

        (await PromoteAsync()).Should().StartWith("baseline=carried");
    }

    [Fact]
    public async Task MastersBaselineFromBeforeAnUnpublishedSetupChange_IsReMeasured()
    {
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");
        repository.Fingerprints["first"] = "fingerprint-first";

        (await PromoteAsync()).Should().Be("baseline=remeasure\nfull=true\nmeasure=false\n");

        Directory.EnumerateFiles(checkout.Paths.Reports).Should().BeEmpty();
        Reason.Should().Be($"no usable {Name}; master's baseline at first predates the measurement setup");
    }

    [Fact]
    public async Task APullRequestsRunArtifact_IsNeverPromoted()
    {
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");
        actions.PullRequestRun(7, 600, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, /*lang=json,strict*/ "{\"from\":\"pr run\"}", null, "fingerprint-head");
        UiChanged();

        (await PromoteAsync()).Should().StartWith("commit=first\nbaseline=stale");
        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"master\"}");
    }

    [Fact]
    public async Task NoBaselineAnywhere_IsMissing()
    {
        (await PromoteAsync()).Should().Be("baseline=missing\nfull=true\nmeasure=false\n");

        Reason.Should().Be($"no usable {Name} and no baseline from master");
    }
}
