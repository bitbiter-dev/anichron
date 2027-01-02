using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class SeederTests : IDisposable
{
    private static readonly DateTimeOffset Weekly = DateTimeOffset.Parse("2026-12-06T03:00:00Z", System.Globalization.CultureInfo.InvariantCulture);

    private readonly UiCheckout checkout = new();
    private readonly FakeRepository repository;
    private readonly FakeActions actions = new();
    private readonly Seeder seeder;

    public SeederTests()
    {
        repository = new FakeRepository(checkout.Paths.Root);
        seeder = new Seeder(repository, actions, new MeasurementSetup(repository, CancellationToken.None), checkout.Paths, CancellationToken.None);
    }

    public void Dispose() => checkout.Dispose();

    private static DateTimeOffset At(string time) => DateTimeOffset.Parse(time, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The weekly full run's baseline, published at <paramref name="published"/> by run 901. Newer weekly runs have
    /// none yet (903) or an expired one (902); an older one (900) published earlier.
    /// </summary>
    /// <param name="published">When run 901 published it.</param>
    private void WeeklyBaseline(DateTimeOffset published)
    {
        actions.WeeklyRuns = [903, 902, 901, 900];
        actions.RunListed[(902, ArtifactNames.Incremental)] = [new Artifact(91, ArtifactNames.Incremental, true, At("2099-01-01T00:00:00Z"), new ArtifactRun(902, "master", null))];
        actions.RunListed[(901, ArtifactNames.Incremental)] = [new Artifact(92, ArtifactNames.Incremental, false, published, new ArtifactRun(901, "master", null))];
        actions.RunListed[(900, ArtifactNames.Incremental)] = [new Artifact(93, ArtifactNames.Incremental, false, At("2026-11-29T03:00:00Z"), new ArtifactRun(900, "master", null))];
    }

    private void PullRequestRun(DateTimeOffset started, string? report = /*lang=json,strict*/ "{\"from\":\"pr\"}", string? commit = "measured", string? setup = "fingerprint-head")
        => actions.PullRequestRun(7, 500, At("2026-12-07T10:00:00Z"), started, report, commit, setup);

    [Fact]
    public async Task NoArtifact_SeedsNothing()
    {
        (await seeder.SeedAsync(null)).Should().BeNull();

        checkout.Reports.Exists.Should().BeFalse();
    }

    [Fact]
    public async Task MastersNewestAncestor_Seeds()
    {
        repository.Commit("first", depth: 1).Commit("second", depth: 2);
        actions.Master("0123456789abcdef0123456789abcdef01234567", /*lang=json,strict*/ "{\"from\":\"unknown\"}");
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"first\"}");
        actions.Master("second", /*lang=json,strict*/ "{\"from\":\"second\"}");
        checkout.Baseline("{}", setup: "stale");

        (await seeder.SeedAsync(null)).Should().Be(new Seed(SeedSource.Master, "second"));

        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"second\"}");
        checkout.Reports.Commit.Should().Be("second");
        File.Exists(checkout.Reports.SetupFile).Should().BeFalse();
    }

    [Fact]
    public async Task AnAncestorOfEqualDepth_KeepsTheFirstListed()
    {
        repository.Commit("one", depth: 3).Commit("other", depth: 3);
        actions.Master("one", /*lang=json,strict*/ "{\"from\":\"one\"}");
        actions.Master("other", /*lang=json,strict*/ "{\"from\":\"other\"}");

        (await seeder.FromMasterAsync()).Should().Be("one");
    }

    [Fact]
    public async Task AnArtifactNotOfMasterNotAnAncestorOrExpired_IsPassedOver()
    {
        repository.Commit("branch", depth: 9).Commit("ahead", depth: 9, ancestor: false).Commit("expired", depth: 9).Commit("kept", depth: 1);
        actions.Master("branch", "{}", branch: "topic");
        actions.Master("ahead", "{}");
        actions.Add(ArtifactNames.Incremental, new ArtifactRun(77, "master", "expired"), null, expired: true);
        actions.Add(ArtifactNames.Incremental, new ArtifactRun(78, "master", null), null);
        actions.Master("kept", /*lang=json,strict*/ "{\"from\":\"kept\"}");

        (await seeder.FromMasterAsync()).Should().Be("kept");
    }

    [Fact]
    public async Task AListingThatFails_SeedsNothing()
    {
        repository.Commit("first");
        actions.Master("first", "{}");
        actions.FailingListings.Add(ArtifactNames.Incremental);

        (await seeder.SeedAsync(null)).Should().BeNull();
    }

    [Fact]
    public async Task AnArtifactThatCannotBeFetched_SeedsNothing()
    {
        repository.Commit("first");
        actions.Master("first", null);

        (await seeder.FromMasterAsync()).Should().BeNull();
        checkout.Reports.Exists.Should().BeFalse();
    }

    [Fact]
    public async Task AnArtifactThatHoldsNoReport_SeedsNothing()
    {
        repository.Commit("first");
        actions.Empty.Add(actions.Master("first", null).Id);

        (await seeder.FromMasterAsync()).Should().BeNull();
        checkout.Reports.Exists.Should().BeFalse();
    }

    [Fact]
    public async Task WithAPullRequestAndNoRunOfIt_MasterSeeds()
    {
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");

        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.Master, "base"));
        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"master\"}");
    }

    [Fact]
    public async Task ThePullRequestsNewestRun_SeedsWhateverItsOutcome()
    {
        repository.Commit("first").Commit("second", depth: 2);
        actions.Master("first", /*lang=json,strict*/ "{\"from\":\"master\"}");
        actions.PullRequestRun(7, 501, At("2026-12-02T10:00:00Z"), At("2026-12-02T09:00:00Z"), /*lang=json,strict*/ "{\"from\":\"failed run\"}", "second", "fingerprint-head");
        actions.PullRequestRun(7, 500, At("2026-12-01T10:00:00Z"), At("2026-12-01T09:00:00Z"), /*lang=json,strict*/ "{\"from\":\"passing run\"}", "first", "fingerprint-head");

        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.PullRequest, "second"));

        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"failed run\"}");
        checkout.Reports.Commit.Should().Be("second");
        File.Exists(checkout.Reports.SetupFile).Should().BeFalse();
    }

    [Fact]
    public async Task AnExpiredRun_IsPassedOver()
    {
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");
        actions.Add(ArtifactNames.Run(7), new ArtifactRun(500, "topic", "x"), At("2026-12-09T10:00:00Z"), expired: true);

        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.Master, "base"));
    }

    [Fact]
    public async Task ARunStartedAfterTheNewestWeeklyBaseline_Seeds()
    {
        repository.Commit("measured");
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");
        WeeklyBaseline(Weekly);
        PullRequestRun(Weekly.AddSeconds(1));

        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.PullRequest, "measured"));
        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"pr\"}");
    }

    [Fact]
    public async Task ARunStartedAsTheNewestWeeklyBaseline_Seeds()
    {
        repository.Commit("measured");
        WeeklyBaseline(Weekly);
        PullRequestRun(Weekly);

        (await seeder.SeedAsync(7))!.Source.Should().Be(SeedSource.PullRequest);
    }

    [Fact]
    public async Task AWeeklyRunsNewestBaseline_IsTheCutoff()
    {
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");
        actions.WeeklyRuns = [903];
        actions.RunListed[(903, ArtifactNames.Incremental)] =
        [
            new Artifact(91, ArtifactNames.Incremental, false, Weekly.AddDays(-1), new ArtifactRun(903, "master", null)),
            new Artifact(92, ArtifactNames.Incremental, false, Weekly, new ArtifactRun(903, "master", null)),
        ];
        PullRequestRun(Weekly.AddSeconds(-1));

        (await seeder.SeedAsync(7))!.Source.Should().Be(SeedSource.Weekly);
    }

    [Fact]
    public async Task ARunStartedBeforeTheNewestWeeklyBaseline_IsPassedOverForMasters()
    {
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");
        WeeklyBaseline(Weekly);
        PullRequestRun(Weekly.AddSeconds(-1));

        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.Weekly, "base"));
        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"master\"}");
        actions.Downloads.Should().ContainSingle();
    }

    [Fact]
    public async Task AWeeklyRunWhoseListingFails_IsSkipped()
    {
        WeeklyBaseline(Weekly);
        actions.FailingRunListings.Add(901);
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");
        PullRequestRun(At("2026-12-01T00:00:00Z"));

        (await seeder.SeedAsync(7))!.Source.Should().Be(SeedSource.PullRequest, "run 900's older baseline is then the cutoff");
    }

    [Fact]
    public async Task NoWeeklyRunWithABaseline_DoesNotPassARunOver()
    {
        actions.WeeklyRuns = [903];
        repository.Commit("measured");
        PullRequestRun(At("2020-01-01T00:00:00Z"));

        (await seeder.SeedAsync(7))!.Source.Should().Be(SeedSource.PullRequest);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ARunThatCannotBeChecked_IsPassedOverForMasters(bool startKnown, bool weeklyListed)
    {
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");
        WeeklyBaseline(Weekly);
        PullRequestRun(At("2026-12-07T09:00:00Z"));
        if (!startKnown)
            actions.Started.Remove(500);
        if (!weeklyListed)
            actions.WeeklyRuns = null;

        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.Unchecked, "base"));
    }

    [Fact]
    public async Task ARunThatNamesNoStart_IsPassedOverForMasters()
    {
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");
        actions.PullRequestRun(7, 500, At("2026-12-07T10:00:00Z"), null, "{}", "measured", "fingerprint-head");

        (await seeder.SeedAsync(7))!.Source.Should().Be(SeedSource.Unchecked);
    }

    [Fact]
    public async Task ARunThatCannotBeFetched_FallsBackToMasters()
    {
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");
        PullRequestRun(At("2026-12-07T09:00:00Z"), report: null);

        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.Unchecked, "base"));
        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"master\"}");
    }

    [Fact]
    public async Task ARunUnderThisSetupWhoseCommitIsNotHere_SeedsWithoutACommit()
    {
        checkout.Baseline("{}", commit: "old", setup: "old");
        PullRequestRun(At("2026-12-07T09:00:00Z"), commit: "0123456789abcdef0123456789abcdef01234567");

        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.PullRequest, null));

        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"pr\"}");
        File.Exists(checkout.Reports.CommitFile).Should().BeFalse();
        File.Exists(checkout.Reports.SetupFile).Should().BeFalse();
    }

    [Fact]
    public async Task ARunThatRecordedNoCommit_SeedsWithoutOne()
    {
        PullRequestRun(At("2026-12-07T09:00:00Z"), commit: null);

        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.PullRequest, null));
    }

    [Theory]
    [InlineData("fingerprint-before")]
    [InlineData(null)]
    public async Task ARunMeasuredUnderAnotherOrNoSetup_IsPassedOverForMasters(string? setup)
    {
        repository.Commit("measured");
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");
        PullRequestRun(At("2026-12-07T09:00:00Z"), setup: setup);

        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.Setup, "base"));
        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"master\"}");
    }

    [Fact]
    public async Task APassedOverRunAndNoMasterBaseline_SeedNothing()
    {
        PullRequestRun(At("2026-12-07T09:00:00Z"), setup: "fingerprint-before");

        (await seeder.SeedAsync(7)).Should().BeNull();
        checkout.Reports.Exists.Should().BeFalse();
    }

    [Fact]
    public async Task AFetchedArtifact_IsDeletedOnceDisposed()
    {
        var artifact = actions.Master("base", "{}");

        var fetched = await seeder.FetchAsync(artifact);
        var directory = fetched!.Files.Directory;
        fetched.Dispose();

        Directory.Exists(directory).Should().BeFalse();
    }

    [Fact]
    public async Task AnArtifactThatCannotBeFetched_LeavesNoDirectory()
    {
        (await seeder.FetchAsync(actions.Master("base", null))).Should().BeNull();

        Directory.Exists(actions.DownloadedInto.Should().ContainSingle().Which).Should().BeFalse();
    }

    [Fact]
    public async Task ARedBaseline_NeverSeedsAPullRequestOrALocalRun()
    {
        repository.Commit("green").Commit("red", depth: 2);
        actions.Master("green", /*lang=json,strict*/ "{\"from\":\"green\"}");
        actions.Red("red", /*lang=json,strict*/ "{\"from\":\"red\"}");

        (await seeder.SeedAsync(null)).Should().Be(new Seed(SeedSource.Master, "green"));
        (await seeder.SeedAsync(7)).Should().Be(new Seed(SeedSource.Master, "green"));
    }
}
