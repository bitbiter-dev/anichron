using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class MeasurementTests : IDisposable
{
    private readonly UiCheckout checkout = new();
    private readonly FakeRepository repository;
    private readonly FakeActions actions = new();
    private readonly StringWriter log = new();
    private readonly Measurement measurement;

    public MeasurementTests()
    {
        repository = new FakeRepository(checkout.Paths.Root);
        var setup = new MeasurementSetup(repository, CancellationToken.None);
        measurement = new Measurement(repository, new Seeder(repository, actions, setup, checkout.Paths, CancellationToken.None), setup, checkout.Paths, CancellationToken.None);
    }

    public void Dispose()
    {
        log.Dispose();
        checkout.Dispose();
    }

    private string[] Said => log.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public async Task TheMergeBase_IsTheRefs()
    {
        repository.MergeBases["origin/master"] = "merge-base";

        (await measurement.MergeBaseAsync("origin/master")).Should().Be("merge-base");
    }

    [Fact]
    public async Task NoMergeBase_ExitsTwo()
    {
        var stop = await FluentActions.Awaiting(() => measurement.MergeBaseAsync("missing")).Should().ThrowAsync<ToolStopException>()
            .WithMessage("cannot find a merge-base with 'missing'; fetch it or pass --base <ref>");
        stop.Which.ExitCode.Should().Be(2);
    }

    [Fact]
    public async Task TheUiFilesChanged_AreRelativeToTheUi()
    {
        repository.ChangedInUi("base", "src/shared/a.ts", "package.json");
        repository.Changed["base"].Add("README.md");

        (await measurement.UiChangedSinceAsync("base")).Should().Equal("src/shared/a.ts", "package.json");
    }

    [Fact]
    public async Task ALocalBaselineWhoseCommitIsKnown_IsKept()
    {
        checkout.Baseline(/*lang=json,strict*/ "{\"from\":\"local\"}", commit: "base");
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");

        (await measurement.SeedAsync(null, log)).Should().Be("base");

        Said.Should().BeEmpty();
        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"local\"}");
        actions.Downloads.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0123456789abcdef0123456789abcdef01234567")]
    public async Task ALocalBaselineWhoseCommitIsUnknown_IsDiscarded(string? commit)
    {
        checkout.Baseline(/*lang=json,strict*/ "{\"from\":\"local\"}", commit, setup: "old");

        (await measurement.SeedAsync(null, log)).Should().BeNull();

        Said.Should().Equal(
            "discarding the local baseline; the commit it was measured on is unknown",
            "no incremental baseline from master; every mutant runs");
        Directory.EnumerateFiles(checkout.Paths.Reports).Should().BeEmpty();
    }

    [Fact]
    public async Task ADiscardedBaseline_IsReplacedFromMaster()
    {
        checkout.Baseline(/*lang=json,strict*/ "{\"from\":\"local\"}", "0123456789abcdef0123456789abcdef01234567");
        actions.Master("base", /*lang=json,strict*/ "{\"from\":\"master\"}");

        (await measurement.SeedAsync(null, log)).Should().Be("base");

        Said.Should().Equal(
            "discarding the local baseline; the commit it was measured on is unknown",
            "seeded the incremental baseline from master's artifact at base");
        checkout.Read("reports/stryker-incremental.json").Should().Be(/*lang=json,strict*/ "{\"from\":\"master\"}");
    }

    [Fact]
    public async Task ASeedFromThePullRequestsRun_SaysSo()
    {
        repository.Commit("measured");
        actions.PullRequestRun(7, 500, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "{}", "measured", "fingerprint-head");

        (await measurement.SeedAsync(7, log)).Should().Be("measured");

        Said.Should().Equal("seeded the incremental baseline from the PR's run at measured");
    }

    [Fact]
    public async Task ASeedFromThePullRequestsRunOnACommitNotHere_SaysSo()
    {
        actions.PullRequestRun(7, 500, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "{}", "elsewhere", "fingerprint-head");

        (await measurement.SeedAsync(7, log)).Should().BeNull();

        Said.Should().Equal("seeded the incremental baseline from the PR's run, measured under this setup on a commit this checkout lacks");
    }

    [Theory]
    [InlineData("fingerprint-before", true, "the PR's run was measured under another setup; seeded the incremental baseline from master's artifact at base")]
    [InlineData("fingerprint-head", false, "the PR's run cannot be checked or fetched; seeded the incremental baseline from master's artifact at base")]
    public async Task ASeedFromMasterInsteadOfThePullRequestsRun_SaysWhy(string setup, bool started, string said)
    {
        actions.Master("base", "{}");
        actions.PullRequestRun(7, 500, DateTimeOffset.UnixEpoch, started ? DateTimeOffset.UnixEpoch : null, "{}", "base", setup);

        (await measurement.SeedAsync(7, log)).Should().Be("base");

        Said.Should().Equal(said);
    }

    [Fact]
    public async Task ASeedFromMasterInsteadOfARunBeforeTheWeeklyRun_SaysSo()
    {
        actions.Master("base", "{}");
        actions.WeeklyRuns = [901];
        actions.RunListed[(901, ArtifactNames.Incremental)] = [new Artifact(92, ArtifactNames.Incremental, false, DateTimeOffset.MaxValue, new ArtifactRun(901, "master", null))];
        actions.PullRequestRun(7, 500, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "{}", "base", "fingerprint-head");

        await measurement.SeedAsync(7, log);

        Said.Should().Equal("the PR's run predates the weekly full run; seeded the incremental baseline from master's artifact at base");
    }

    [Fact]
    public async Task ASeedFromMasterWithNoRunOfThePullRequest_SaysMastersOnly()
    {
        actions.Master("base", "{}");

        await measurement.SeedAsync(7, log);

        Said.Should().Equal("seeded the incremental baseline from master's artifact at base");
    }

    [Fact]
    public async Task SetupFilesChangedSinceTheBaselinesCommit_AreNamed()
    {
        repository.ChangedInUi("base", "patches/a.patch", "stryker.config.json");

        await measurement.NoteDriftAsync("base", log);

        Said.Should().Equal(
            "the measurement setup changed since the baseline's commit: patches/a.patch stryker.config.json; incremental here, the master push re-measures every mutant");
    }

    [Fact]
    public async Task AnUnchangedSetupOrNoCommit_SaysNothing()
    {
        repository.ChangedInUi("base", "src/shared/a.ts");

        await measurement.NoteDriftAsync("base", log);
        await measurement.NoteDriftAsync(null, log);

        Said.Should().BeEmpty();
        repository.Calls.Should().Equal("changed base");
    }

    [Fact]
    public async Task ARunUnderTheCommittedSetup_RecordsHeadAndItsSetup()
    {
        checkout.Baseline("{}");

        await measurement.RecordAsync(everyMutant: false);

        checkout.Reports.Commit.Should().Be("head");
        checkout.Reports.Setup.Should().Be("fingerprint-head");
    }

    [Fact]
    public async Task ARunFromASeedWhoseSetupDidNotDrift_RecordsHead()
    {
        repository.Commit("seed").ChangedInUi("seed", "src/shared/a.ts");
        checkout.Baseline("{}", commit: "seed");

        await measurement.RecordAsync(everyMutant: false);

        checkout.Reports.Commit.Should().Be("head");
    }

    [Fact]
    public async Task ARunFromASeedUnderAnotherSetup_RecordsTheSeedsCommitAndSetup()
    {
        repository.Commit("seed").ChangedInUi("seed", "stryker/static-leaks.ts");
        checkout.Baseline("{}", commit: "seed", setup: "stale");

        await measurement.RecordAsync(everyMutant: false);

        checkout.Reports.Commit.Should().Be("seed");
        checkout.Reports.Setup.Should().Be("fingerprint-seed");
    }

    [Fact]
    public async Task ARunOfEveryMutant_RecordsHeadWhateverItWasSeededFrom()
    {
        repository.Commit("seed").ChangedInUi("seed", "stryker/static-leaks.ts");
        checkout.Baseline("{}", commit: "seed");

        await measurement.RecordAsync(everyMutant: true);

        checkout.Reports.Commit.Should().Be("head");
        checkout.Reports.Setup.Should().Be("fingerprint-head");
    }

    [Fact]
    public async Task ARunFromASeedWhoseCommitIsUnknown_RecordsHead()
    {
        repository.ChangedInUi("gone", "stryker/static-leaks.ts");
        checkout.Baseline("{}", commit: "gone");

        await measurement.RecordAsync(everyMutant: false);

        checkout.Reports.Commit.Should().Be("head");
    }

    [Fact]
    public async Task ARunOnAnUncommittedSetup_RecordsNothing()
    {
        repository.SetupDirty = true;
        checkout.Baseline("{}", commit: "base", setup: "old");

        await measurement.RecordAsync(everyMutant: false);

        File.Exists(checkout.Reports.CommitFile).Should().BeFalse();
        File.Exists(checkout.Reports.SetupFile).Should().BeFalse();
        checkout.Reports.Exists.Should().BeTrue();
    }
}
