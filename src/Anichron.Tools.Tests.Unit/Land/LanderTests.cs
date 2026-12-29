using Anichron.Testing.Time;
using Anichron.Tools.Land;
using static Anichron.Tools.Tests.Unit.Land.FakeGitHub;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed class LanderTests : IAsyncDisposable
{
    private const string Done = "| pr-shape | DONE | done | title and body as shown |";

    private readonly Timeline timeline = new();
    private readonly List<string> events = [];
    private readonly List<string> steps = [];
    private readonly StringWriter log = new();
    private readonly CancellationTokenSource signal = new();
    private readonly Dictionary<string, string> environment = new()
    {
        ["LAND_POLL_SECONDS"] = "0",
        ["LAND_TIMEOUT_MINUTES"] = "0",
        ["LAND_MERGE_SECONDS"] = "0",
        ["LAND_MERGE_CALL_SECONDS"] = "120",
    };

    private readonly FakeGit git;
    private readonly FakeGitHub gitHub;

    public LanderTests()
    {
        git = new FakeGit(events);
        gitHub = new FakeGitHub(git, timeline, events, signal);
    }

    private string Output => log.ToString();

    private string[] Lines => Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        signal.Dispose();
        await log.DisposeAsync();
    }

    private Task<int> StartLandingAsync()
        => Dispatched.RunAsync(
            "land",
            (seams, ct) => LandTool.RunAsync(
                [],
                new LandSeams(gitHub, git, timeline.Clock, name => environment.GetValueOrDefault(name), directory => events.Add($"enter {directory}"), (work, token) => work(NoteAsync, token), seams.Say, log),
                ct),
            log,
            signal.Token);

    private Task NoteAsync(string step)
    {
        steps.Add(step);
        return Task.CompletedTask;
    }

    private Task<int> LandAsync(int timeoutMinutes = 0, int mergeSeconds = 0)
    {
        environment["LAND_TIMEOUT_MINUTES"] = $"{timeoutMinutes}";
        environment["LAND_MERGE_SECONDS"] = $"{mergeSeconds}";
        return StartLandingAsync();
    }

    private IEnumerable<string> Cancelled => events.Where(e => e.StartsWith("cancel ", StringComparison.Ordinal));

    /// <summary>The last call that did more than list runs, which a stop does after the PR is a draft again.</summary>
    private string? LastChange => events.FindLast(e => !e.StartsWith("runs ", StringComparison.Ordinal));

    private void Draft() => gitHub.IsDraft = true;

    private void ListLate(int ciFrom, int codeQlFrom)
    {
        gitHub.ListedLate =
        [
            (ciFrom, "ci.yml", Summary(5, "2026-11-13T10:00:06Z")),
            (codeQlFrom, "codeql.yml", Summary(6, "2026-11-13T10:00:06Z")),
        ];
        gitHub.Pending[5] = gitHub.Pending[6] = 1;
    }

    private void MasterMovesWhenBehind() => gitHub.OnBehind = () => git.MasterAhead = true;

    [Fact]
    public async Task AGreenReadyPr_IsMergedAndCleanedUp()
    {
        (await LandAsync()).Should().Be(0);

        var merged = git.History.Single(sha => sha.StartsWith("00000000", StringComparison.Ordinal) && sha != Shas.Head0);
        events.Should().ContainInOrder("merged master", $"push {merged}", $"merge {merged}");
        events[events.IndexOf($"merge {merged}") + 1].Should().Be("enter /repo", "a merge that succeeds is not checked again");
        git.Remote.Should().Be(merged);
        events.Should().NotContain(["ready", "draft"], "a ready PR stays ready");
        events.Should().Contain("run 3").And.NotContain("run 1", "the newest run of the pushed commit is waited for");
        git.WorktreeRemoved.Should().BeTrue();
        git.BranchDeleted.Should().BeTrue();
        events.Should().ContainInOrder(
            "enter /repo", "remove /repo/.claude/worktrees/feature from /repo", "delete feature from /repo", "prune from /repo");
        Lines.Should().ContainInOrder(
            "land: merged origin/master into feature",
            "land: pushed feature",
            $"land: PR #7 is ready at {merged}; waiting for CI and CodeQL",
            "land: ci: Changes: success",
            "land: codeql: Analyze (C#): success",
            "land: every required check passed",
            "land: merged PR #7",
            "land: removed /repo/.claude/worktrees/feature and branch feature");
    }

    [Fact]
    public async Task ALanding_NotesEachStep_WithItsPrOnceItIsKnown()
    {
        (await LandAsync()).Should().Be(0);

        steps.Should().Equal("merging master", "PR #7: waiting for CI", "PR #7: merging the PR", "PR #7: cleaning up");
    }

    [Fact]
    public async Task AStoppedLanding_NotesThatItStops()
    {
        gitHub.RunViews[3] = Run(3, "failure", "Changes", "success", "2026-11-13T10:00:03Z");

        (await LandAsync()).Should().Be(1);

        steps.Should().Equal("merging master", "PR #7: waiting for CI", "PR #7: stopping");
    }

    [Fact]
    public async Task WithNoPr_NothingIsPushedAndTheDraftPrIsAskedFor()
    {
        gitHub.Exists = false;

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(
            "land: feature has no open PR: open the draft PR with ## Done first (.claude/docs/definition-of-done.md)");
        git.Remote.Should().Be(Shas.Head0);
    }

    [Fact]
    public async Task APrIntoAnotherBranch_IsNotLanded()
    {
        gitHub.Base = "next";

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith("land: PR #7 goes into next, not master");
        events.Should().NotContain(["body", "draft"]);
        git.Remote.Should().Be(Shas.Head0);
    }

    [Fact]
    public async Task ABranchWithTwoOpenPrs_IsNotLanded()
    {
        gitHub.Others.Add(new OpenPullRequest(8, false, "next"));

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith("land: feature has more than one open PR (#7, #8): close all but the one to land");
        events.Should().NotContain(["body", "draft"]);
        git.Remote.Should().Be(Shas.Head0);
    }

    [Fact]
    public async Task ASecondPrOpenedWhileCiRan_PutsThePrBackToDraft()
    {
        gitHub.MergeStates.Clear();
        gitHub.MergeStates.AddRange(["BEHIND", "CLEAN"]);
        gitHub.OnBehind = () =>
        {
            git.MasterAhead = true;
            gitHub.Others.Add(new OpenPullRequest(8, false, "next"));
        };

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. feature has more than one open PR (#7, #8): close all but the one to land");
        gitHub.IsDraft.Should().BeTrue();
    }

    [Fact]
    public async Task AMergedPrOfAReusedBranchName_IsIgnored()
    {
        gitHub.State = "MERGED";

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain("open the draft PR with ## Done first");
    }

    [Fact]
    public async Task ADraftPr_IsPushedAndItsDraftRunsAwaitedBeforeItIsMarkedReady()
    {
        Draft();

        (await LandAsync()).Should().Be(0);

        gitHub.RemoteAtReady.Should().Equal([git.Head], "no ready run starts on the old head");
        events.Should().ContainInOrder(
            $"push {git.Head}", $"runs ci.yml {git.Head}", $"runs codeql.yml {git.Head}", "ready", "run 3", "run 4", $"merge {git.Head}");
        events.Should().NotContain([$"runs ci.yml {Shas.Head0}", $"runs codeql.yml {Shas.Head0}", "draft"]);
    }

    [Fact]
    public async Task ARedCiRun_IsNotMergedAndThePrIsADraftAgain()
    {
        Draft();
        gitHub.RunViews[3] = Run(3, "failure", "Changes", "success", "2026-11-13T10:00:03Z");

        (await LandAsync()).Should().Be(1);

        events.Should().NotContain(e => e.StartsWith("merge ", StringComparison.Ordinal));
        LastChange.Should().Be("draft");
        gitHub.IsDraft.Should().BeTrue();
        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. CI: failure https://ci/3. CodeQL: success https://ci/4");
        git.WorktreeRemoved.Should().BeFalse();
        Output.Should().NotContain("could not be made a draft again");
    }

    [Fact]
    public async Task ARedCodeQlRun_IsNotMerged()
    {
        gitHub.RunViews[4] = Run(4, "failure", "Analyze (C#)", "failure", "2026-11-13T10:00:04Z");

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. CI: success https://ci/3. CodeQL: failure https://ci/4 (Analyze (C#))");
    }

    [Fact]
    public async Task AMergeGitHubRefuses_FailsKeepsTheWorktreeAndLeavesThePassedPrReady()
    {
        Draft();
        gitHub.MergeRefused = true;

        (await LandAsync()).Should().Be(1);

        git.WorktreeRemoved.Should().BeFalse();
        events.Should().NotContain("draft");
        Lines.Should().ContainInOrder(
            "merge refused",
            "land: not merged, PR #7 stays ready: every check passed; run land.sh again. GitHub refused the merge (merge state CLEAN, gh's reason above).");
    }

    [Fact]
    public async Task AMergeRefusedWhileThePrIsBlocked_IsTriedAgainAndMerged()
    {
        Draft();
        gitHub.MergeRefusals = 3;
        gitHub.MergeStates[0] = "BLOCKED";

        (await LandAsync(mergeSeconds: 60)).Should().Be(0);

        events.Count(e => e.StartsWith("merge ", StringComparison.Ordinal)).Should().Be(4);
        Lines.Count(line => line == "land: GitHub refused the merge of a BLOCKED PR; trying again every 0s").Should().Be(1);
    }

    [Fact]
    public async Task AMergeRefusedWhileThePrIsUnknown_IsTriedAgain()
    {
        gitHub.MergeRefusals = 1;
        gitHub.MergeStates[0] = "UNKNOWN";

        (await LandAsync(mergeSeconds: 60)).Should().Be(0);

        events.Count(e => e.StartsWith("merge ", StringComparison.Ordinal)).Should().Be(2);
    }

    [Fact]
    public async Task AMergeStillRefusedWhenTheWindowEnds_Stops()
    {
        Draft();
        gitHub.MergeRefused = true;
        gitHub.MergeStep = TimeSpan.FromSeconds(30);
        gitHub.MergeStates[0] = "BLOCKED";

        (await LandAsync(mergeSeconds: 60)).Should().Be(1);

        events.Count(e => e.StartsWith("merge ", StringComparison.Ordinal)).Should().Be(2, "the second refusal comes at the window's end");
        Lines.Should().EndWith(
            "land: not merged, PR #7 stays ready: every check passed; run land.sh again. GitHub refused the merge (merge state BLOCKED, gh's reason above).");
    }

    [Fact]
    public async Task AMergeThatCannotReachGitHubOnACleanPr_IsTriedAgainAndMerged()
    {
        Draft();
        gitHub.MergeOutages = 2;

        (await LandAsync(mergeSeconds: 60)).Should().Be(0);

        events.Count(e => e.StartsWith("merge ", StringComparison.Ordinal)).Should().Be(3);
        Lines.Count(line => line == "land: gh pr merge could not reach GitHub; trying again every 0s").Should().Be(1);
        Lines.Should().EndWith("land: removed /repo/.claude/worktrees/feature and branch feature");
    }

    [Fact]
    public async Task AMergeStillUnreachableWhenTheWindowEnds_LeavesThePassedPrReadyAndSaysSo()
    {
        Draft();
        gitHub.MergeOutages = 5;
        gitHub.MergeStep = TimeSpan.FromSeconds(30);

        (await LandAsync(mergeSeconds: 60)).Should().Be(1);

        events.Count(e => e.StartsWith("merge ", StringComparison.Ordinal)).Should().Be(2, "the second outage comes at the window's end");
        events[^1].Should().NotBe("draft");
        Lines.Should().EndWith(
            "land: not merged, PR #7 stays ready: every check passed; run land.sh again. gh pr merge could not reach GitHub within 60s (gh's reason above).");
    }

    [Fact]
    public async Task AMergeStillUnreachableWhenTheWindowEndsOnABehindPr_MergesMasterInAndRunsCiAgain()
    {
        Draft();
        gitHub.MergeOutages = 2;
        gitHub.MergeStep = TimeSpan.FromSeconds(30);
        gitHub.MergeStates.Clear();
        gitHub.MergeStates.AddRange(["BEHIND", "BEHIND", "CLEAN"]);
        MasterMovesWhenBehind();

        (await LandAsync(mergeSeconds: 60)).Should().Be(0);

        events.Count(e => e.StartsWith("merge ", StringComparison.Ordinal)).Should().Be(3);
        Lines.Should().Contain("land: master moved while CI ran; merging it in and running CI again");
    }

    [Fact]
    public async Task OutagesAndRefusalsWhileBlocked_AreEachAnnouncedOnce()
    {
        gitHub.MergeOutages = 3;
        gitHub.MergeRefusals = 3;
        gitHub.MergeStates[0] = "BLOCKED";

        (await LandAsync(mergeSeconds: 60)).Should().Be(0);

        events.Count(e => e.StartsWith("merge ", StringComparison.Ordinal)).Should().Be(7);
        Lines.Count(line => line == "land: gh pr merge could not reach GitHub; trying again every 0s").Should().Be(1);
        Lines.Count(line => line == "land: GitHub refused the merge of a BLOCKED PR; trying again every 0s").Should().Be(1);
    }

    [Fact]
    public async Task ARefusalInAnyOtherMergeState_StopsAtOnceAndNamesIt()
    {
        Draft();
        gitHub.MergeRefused = true;
        gitHub.MergeStates.Clear();
        gitHub.MergeStates.AddRange(["DIRTY"]);

        (await LandAsync(mergeSeconds: 60)).Should().Be(1);

        events.Count(e => e.StartsWith("merge ", StringComparison.Ordinal)).Should().Be(1);
        Output.Should().Contain("merge state DIRTY");
    }

    [Fact]
    public async Task AMergeCallThatHangsAfterGitHubMerged_IsLandedAndCleanedUp()
    {
        gitHub.MergeHangs = true;
        var landing = StartLandingAsync();
        timeline.Watch(landing);

        await timeline.ExpectAsync(new TimerArmed(TimeSpan.FromSeconds(120)), new Called("merge hangs"));
        timeline.Clock.Advance(TimeSpan.FromSeconds(119));
        timeline.Unread.Should().BeEmpty();
        timeline.Clock.Advance(TimeSpan.FromSeconds(1));

        await timeline.ExpectAsync(new TimerFired(TimeSpan.FromSeconds(120)), new Finished(TaskStatus.RanToCompletion));
        (await landing).Should().Be(0);
        Lines.Should().ContainInOrder(
            "land: gh pr merge did not return within 120s", "land: merged PR #7");
        git.WorktreeRemoved.Should().BeTrue();
    }

    [Fact]
    public async Task APrClosedWhenItIsMerged_IsNotMadeADraft()
    {
        Draft();
        gitHub.MergeCloses = true;

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(
            "land: PR #7 is closed; not making it a draft. GitHub refused the merge (merge state CLEAN, gh's reason above).");
        events[^1].Should().NotBe("draft");
    }

    [Fact]
    public async Task AStopAfterTheMerge_MakesNoDraftOfTheMergedPr()
    {
        Draft();
        gitHub.MergeHangs = true;
        gitHub.SignalOnMerge = true;
        gitHub.OnMerge = () => gitHub.Pending[3] = int.MaxValue;
        var landing = WatchLandingAsync();

        await timeline.ExpectAsync(
            new TimerArmed(TimeSpan.FromSeconds(120)), new Called("merge hangs"), new Finished(TaskStatus.RanToCompletion));
        (await landing).Should().Be(3);
        Cancelled.Should().BeEmpty();

        Lines.Should().EndWith(
            "land: PR #7 is merged; not making it a draft, and not cleaned up. land.sh was stopped by a signal.");
        events[^1].Should().NotBe("draft");
        git.WorktreeRemoved.Should().BeFalse();
    }

    [Fact]
    public async Task AConflictWithMaster_StopsBeforePushingAndSaysHowToResolveIt()
    {
        Draft();
        git.Conflicts = true;
        git.Remote = null;

        (await LandAsync()).Should().Be(1);

        git.Remote.Should().BeNull();
        events.Should().Equal("merge aborted");
        Lines.Should().EndWith(
            "land: merging origin/master failed (see above). Merge it yourself and resolve the conflict, run the tests you touched, run scripts/merge-review.sh and check every hunk it prints against both sides, commit, push, run the dod-reviewer again, and run land.sh again");
    }

    [Fact]
    public async Task AMergeThatChangesAFileNeitherSideChanged_StopsBeforePushing()
    {
        Draft();
        git.ReviewFails = true;

        (await LandAsync()).Should().Be(1);

        git.Remote.Should().Be(Shas.Head0);
        Lines.Should().EndWith(
            "land: a merge on this branch changes files its sides did not (above): restore them, commit, and run land.sh again");
    }

    [Fact]
    public async Task AFailedFetch_Stops()
    {
        git.FetchFails = true;

        (await LandAsync()).Should().Be(1);

        Lines.Should().Equal("land: cannot fetch origin/master");
        events.Should().BeEmpty();
    }

    [Fact]
    public async Task AnUnreadableRemoteBranch_Stops()
    {
        git.RemoteFails = true;

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(["git ls-remote failed: no origin", "land: cannot read origin's feature"]);
    }

    [Fact]
    public async Task AFailedPush_PutsThePrBackToDraft()
    {
        git.PushFails = true;

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith("land: not merged, PR #7 is a draft again. Pushing feature failed.");
        LastChange.Should().Be("draft");
    }

    [Fact]
    public async Task AGitCallThatShouldNotFail_StopsWithItsMessage()
    {
        git.HeadFails = true;

        (await LandAsync()).Should().Be(1);

        Lines.Should().Equal("land: git rev-parse failed: broken");
    }

    [Fact]
    public async Task AFailedJobOfARunStillGoing_StopsAtTheFirstLookAndNamesIt()
    {
        gitHub.StillRunning(3, "Changes", ("Scripts and guards", "failure"));
        gitHub.StillRunning(4, "Analyze (C#)");

        (await LandAsync(timeoutMinutes: 1)).Should().Be(4);

        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. CI: failed https://ci/3 (Scripts and guards). CodeQL: unfinished https://ci/4");
        events.Count(e => e == "run 4").Should().Be(2, "it is found, then looked at once");
        gitHub.IsDraft.Should().BeTrue();
        Lines.Should().ContainInOrder(
            "land: ci run 3 goes on to its end; wait for it in the background: gh run watch 3 --interval 60",
            "land: codeql run 4 goes on to its end; wait for it in the background: gh run watch 4 --interval 60");
        Cancelled.Should().BeEmpty();
        gitHub.StopLists.Should().BeEmpty();
    }

    [Fact]
    public async Task AFailedJobWithCodeQlPassedAndTheGateNotReported_MakesThePrADraftAndNamesTheJob()
    {
        gitHub.StillRunning(3, "Changes", ("E2E — chromium", "failure"));
        gitHub.ChecksWhileRunning = [new("CodeQL", "pass")];

        (await LandAsync(timeoutMinutes: 1)).Should().Be(4);

        ItStoppedOnTheFailedE2EJob();
    }

    [Fact]
    public async Task AFailedJobWhileTheGateOfAnEarlierRunStillShowsPassed_MakesThePrADraft()
    {
        gitHub.StillRunning(3, "Changes", ("E2E — chromium", "failure"));
        gitHub.ChecksWhileRunning = [new("CI gate", "pass"), new("CodeQL", "pass")];

        (await LandAsync(timeoutMinutes: 1)).Should().Be(4);

        ItStoppedOnTheFailedE2EJob();
    }

    [Fact]
    public async Task ASignalWhileTheGateOfAnEarlierRunStillShowsPassed_MakesThePrADraftAndCancelsTheRun()
    {
        PollEvery(30);
        gitHub.StillRunning(3, "Changes");
        gitHub.ChecksWhileRunning = [new("CI gate", "pass"), new("CodeQL", "skipping")];
        var landing = WatchLandingAsync(timeoutMinutes: 10);
        await PollsAsync(1);
        await timeline.ExpectAsync(new TimerArmed(TimeSpan.FromSeconds(30)));

        await signal.CancelAsync();

        (await landing).Should().Be(Dispatched.SignalCode);
        gitHub.IsDraft.Should().BeTrue();
        Cancelled.Should().Equal("cancel 3");
    }

    private void ItStoppedOnTheFailedE2EJob()
    {
        gitHub.IsDraft.Should().BeTrue();
        Cancelled.Should().BeEmpty();
        Output.Should().Contain("gh run watch 3 ").And.NotContain("gh run watch 4 ", "it has ended");
        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. CI: failed https://ci/3 (E2E — chromium). CodeQL: success https://ci/4");
    }

    [Fact]
    public async Task AFailedCodeQlJobWhileCiRuns_StopsAtTheFirstLook()
    {
        gitHub.StillRunning(3, "Changes");
        gitHub.StillRunning(4, "Analyze (C#)", ("Analyze (TypeScript)", "failure"));

        (await LandAsync(timeoutMinutes: 1)).Should().Be(4);

        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. CI: unfinished https://ci/3. CodeQL: failed https://ci/4 (Analyze (TypeScript))");
        Cancelled.Should().BeEmpty();
    }

    [Fact]
    public async Task AFailedJobBeforeTheOtherRunIsListed_NamesThatOneTooOnceItIs()
    {
        gitHub.StillRunning(3, "Changes", ("Docs", "failure"));
        gitHub.StillRunning(4, "Analyze (C#)");
        gitHub.RunsLater["codeql.yml"] = [.. gitHub.Runs["codeql.yml"]];
        gitHub.Runs["codeql.yml"] = [];

        (await LandAsync(timeoutMinutes: 1)).Should().Be(4);
        Output.Should().Contain("gh run watch 3 ").And.Contain("gh run watch 4 ")
            .And.Contain("CI: failed https://ci/3 (Docs). CodeQL: unfinished https://ci/4");
        Cancelled.Should().BeEmpty();
    }

    [Fact]
    public async Task AFailedJobWhoseOtherRunIsNeverListed_StopsAfterAMinute()
    {
        PollEvery(30);
        gitHub.StillRunning(3, "Changes", ("Docs", "failure"));
        gitHub.Runs["codeql.yml"] = [];
        var landing = WatchLandingAsync(timeoutMinutes: 10);

        await PollsAsync(2);
        await timeline.ExpectAsync(new Finished(TaskStatus.RanToCompletion));

        (await landing).Should().Be(4);
        Lines.Should().EndWith("land: not merged, PR #7 is a draft again. CI: failed https://ci/3 (Docs). CodeQL: unfinished no-run");
    }

    [Theory]
    [InlineData("Schema diagram", "failure")]
    [InlineData("CI gate", "failure")]
    [InlineData("Checks", "cancelled")]
    public async Task AJobThatDoesNotStopTheLanding_WaitsForTheRunsEnd(string job, string conclusion)
    {
        gitHub.StillRunning(3, "Changes", (job, conclusion));
        gitHub.Pending[3] = 5;
        gitHub.RunViews[3] = gitHub.RunViews[3] with { Conclusion = "failure" };

        (await LandAsync(timeoutMinutes: 1)).Should().Be(1);

        gitHub.Pending[3].Should().Be(0);
        Output.Should().Contain("CI: failure https://ci/3. CodeQL: success https://ci/4");
    }

    [Theory]
    [InlineData("Mutation — Anichron.Tools (1 of 4)")]
    [InlineData("UI mutation / Shard 1")]
    public async Task AFailedMutationJob_StopsLikeAnyOther(string job)
    {
        gitHub.StillRunning(3, "Changes", (job, "failure"));

        (await LandAsync(timeoutMinutes: 1)).Should().Be(4);

        Output.Should().Contain($"CI: failed https://ci/3 ({job}). CodeQL: success https://ci/4");
        Cancelled.Should().BeEmpty();
    }

    [Fact]
    public async Task TwoFailedJobs_AreBothNamed()
    {
        gitHub.StillRunning(3, "Changes", ("Mutation — Anichron.Core", "failure"), ("E2E — webkit", "failure"));

        (await LandAsync(timeoutMinutes: 1)).Should().Be(4);

        Output.Should().Contain("CI: failed https://ci/3 (Mutation — Anichron.Core, E2E — webkit). CodeQL: success https://ci/4");
    }

    [Fact]
    public async Task AFailedRunThatEnded_LeavesTheOtherGoingOn()
    {
        gitHub.StillRunning(3, "Changes");
        gitHub.RunViews[4] = Run(4, "failure", "Analyze (C#)", "failure", "2026-11-13T10:00:04Z");

        (await LandAsync(timeoutMinutes: 1)).Should().Be(4);

        Cancelled.Should().BeEmpty();
        Output.Should().Contain("gh run watch 3 ").And.NotContain("gh run watch 4 ");
        Output.Should().Contain("CI: unfinished https://ci/3. CodeQL: failure https://ci/4 (Analyze (C#))");
    }

    [Fact]
    public async Task ACancelledRunWithNoNewerOneWhileTheOtherGoesOn_CancelsTheOther()
    {
        gitHub.RunViews[3] = Run(3, "cancelled", "Changes", "success", "2026-11-13T10:00:03Z");
        gitHub.StillRunning(4, "Analyze (C#)");

        (await LandAsync(timeoutMinutes: 1)).Should().Be(1);

        Cancelled.Should().Equal("cancel 4");
        Output.Should().Contain("CI: cancelled https://ci/3. CodeQL: unfinished https://ci/4").And.NotContain("gh run watch");
    }

    [Fact]
    public async Task ACancelledRunBeforeTheOtherIsListed_CancelsThatOneOnceItIs()
    {
        gitHub.RunViews[3] = Run(3, "cancelled", "Changes", "success", "2026-11-13T10:00:03Z");
        gitHub.Runs["codeql.yml"].Clear();
        ListLate(int.MaxValue, 4);

        (await LandAsync(timeoutMinutes: 1)).Should().Be(1);

        Cancelled.Should().Equal("cancel 6");
        Output.Should().Contain("CI: cancelled https://ci/3. CodeQL: unfinished no-run");
    }

    [Fact]
    public async Task AFailedRunBesideACancelledOne_IsStillAFailedJob()
    {
        gitHub.RunViews[4] = Run(4, "cancelled", "Analyze (C#)", "success", "2026-11-13T10:00:04Z");
        gitHub.StillRunning(3, "Changes", ("Docs", "failure"));

        (await LandAsync(timeoutMinutes: 1)).Should().Be(4);

        Cancelled.Should().BeEmpty();
    }

    [Fact]
    public async Task BothRunsFailedAndEnded_LeavesNothingToWaitFor()
    {
        gitHub.RunViews[3] = Run(3, "failure", "Changes", "failure", "2026-11-13T10:00:03Z");
        gitHub.RunViews[4] = Run(4, "failure", "Analyze (C#)", "failure", "2026-11-13T10:00:04Z");

        (await LandAsync(timeoutMinutes: 1)).Should().Be(1);

        Output.Should().Contain("CI: failure https://ci/3 (Changes). CodeQL: failure https://ci/4 (Analyze (C#))").And.NotContain("gh run watch");
    }

    [Fact]
    public async Task TheTimeout_CancelsTheRunsStillGoing()
    {
        gitHub.StillRunning(3, "Changes");
        gitHub.PendingStep = TimeSpan.FromMinutes(1);

        (await LandAsync(timeoutMinutes: 10)).Should().Be(1);

        Output.Should().Contain("CI: timed-out 3");
        Cancelled.Should().Equal("cancel 3");
    }

    [Fact]
    public async Task ASignalWhileCiRuns_CancelsBothRuns()
    {
        PollEvery(30);
        gitHub.StillRunning(3, "Changes");
        gitHub.StillRunning(4, "Analyze (C#)");
        var landing = WatchLandingAsync(timeoutMinutes: 10);
        await PollsAsync(1);
        await timeline.ExpectAsync(new TimerArmed(TimeSpan.FromSeconds(30)));

        await signal.CancelAsync();

        (await landing).Should().Be(Dispatched.SignalCode);
        events.Should().ContainInOrder("draft", "cancel 3", "cancel 4");
        gitHub.StopLists.Should().HaveCount(2, "both runs were seen, so one look is enough");
    }

    [Fact]
    public async Task ASignalAsThePrIsMadeReadyAgain_CancelsTheRunsListedLaterToo()
    {
        git.PushedAlready();
        gitHub.SignalOnReady = true;
        gitHub.StillRunning(3, "Changes");
        gitHub.StillRunning(4, "Analyze (C#)");
        ListLate(5, 6);

        (await LandAsync(timeoutMinutes: 1)).Should().Be(Dispatched.SignalCode);

        Cancelled.Should().Equal("cancel 3", "cancel 4", "cancel 5", "cancel 6");
        gitHub.StopLists.Should().HaveCount(6, "each list takes 10 seconds, and the look lasts a minute");
    }

    [Fact]
    public async Task AStopThatLooksForLateRuns_WaitsAPollBetweenTwoLooks()
    {
        environment["LAND_POLL_SECONDS"] = "30";
        git.PushedAlready();
        gitHub.SignalOnReady = true;
        var landing = WatchLandingAsync(timeoutMinutes: 1);

        await PollsAsync(1);
        await timeline.ExpectAsync(new Finished(TaskStatus.RanToCompletion));

        (await landing).Should().Be(Dispatched.SignalCode);
        gitHub.StopLists.Should().HaveCount(4, "two looks of 20 seconds and the 30 between them pass the minute");
    }

    [Fact]
    public async Task ASignalDuringThePush_CancelsTheOldHeadsRunsAndTheNewHeadsListedLater()
    {
        gitHub.StillRunning(3, "Changes");
        gitHub.StillRunning(4, "Analyze (C#)");
        git.OnPush = signal.Cancel;
        ListLate(7, 8);

        (await LandAsync(timeoutMinutes: 1)).Should().Be(Dispatched.SignalCode);

        Cancelled.Should().Equal("cancel 3", "cancel 4", "cancel 5", "cancel 6");
        gitHub.StopLists.Should().Equal(
            $"ci.yml {Shas.Head0}", $"codeql.yml {Shas.Head0}", $"ci.yml {git.Head}", $"codeql.yml {git.Head}",
            $"ci.yml {Shas.Head0}", $"codeql.yml {Shas.Head0}", $"ci.yml {git.Head}", $"codeql.yml {git.Head}");
    }

    [Fact]
    public async Task ASignalDuringADraftsPush_LeavesADraftAndCancelsTheRunsListedLater()
    {
        Draft();
        git.OnPush = signal.Cancel;
        ListLate(7, 8);

        (await LandAsync(timeoutMinutes: 1)).Should().Be(Dispatched.SignalCode);

        gitHub.IsDraft.Should().BeTrue();
        events.Should().NotContain("ready");
        Cancelled.Should().Equal("cancel 5", "cancel 6");
    }

    [Fact]
    public async Task ASignalWhileTheDraftsRunsAreAwaited_LeavesADraftAndCancelsThem()
    {
        Draft();
        gitHub.DraftRunsListedAfter["ci.yml"] = 1;
        gitHub.OnDraftList = signal.Cancel;
        gitHub.Pending[8] = gitHub.Pending[9] = 1;

        (await LandAsync(timeoutMinutes: 1)).Should().Be(Dispatched.SignalCode);

        gitHub.IsDraft.Should().BeTrue();
        events.Should().NotContain("ready");
        Cancelled.Should().Equal("cancel 8", "cancel 9");
    }

    [Fact]
    public async Task AFailedPushOfAReadyPr_CancelsTheOldHeadsRunsStillGoing()
    {
        git.PushFails = true;
        gitHub.StillRunning(3, "Changes");
        gitHub.StillRunning(4, "Analyze (C#)");

        (await LandAsync()).Should().Be(1);

        Cancelled.Should().Equal("cancel 3", "cancel 4");
        gitHub.StopLists.Should().Equal(
            $"ci.yml {Shas.Head0}", $"codeql.yml {Shas.Head0}", $"ci.yml {git.Head}", $"codeql.yml {git.Head}");
    }

    [Fact]
    public async Task ACancelGitHubRefuses_IsSaidAndTheOtherRunIsStillCancelled()
    {
        git.PushFails = true;
        gitHub.StillRunning(3, "Changes");
        gitHub.StillRunning(4, "Analyze (C#)");
        gitHub.CancelFails = ("Cannot cancel a workflow run that is completed", 1);

        (await LandAsync(timeoutMinutes: 1)).Should().Be(1);

        gitHub.IsDraft.Should().BeTrue();
        Cancelled.Should().Equal("cancel 3", "cancel 4");
        Lines.Should().ContainInOrder(
            "Cannot cancel a workflow run that is completed",
            "land: ci run 3 could not be cancelled",
            "land: cancelled codeql run 4",
            "land: not merged, PR #7 is a draft again. Pushing feature failed.");
    }

    [Fact]
    public async Task ACancelThatCannotReachGitHub_IsTriedAgain()
    {
        git.PushFails = true;
        gitHub.StillRunning(3, "Changes");
        gitHub.CancelFails = ("error connecting to api.github.com", 2);

        (await LandAsync(timeoutMinutes: 1)).Should().Be(1);

        Cancelled.Should().Equal("cancel 3", "cancel 3", "cancel 3");
        Lines.Should().ContainInOrder("land: gh run cancel failed; trying again every 0s", "land: cancelled ci run 3");
        gitHub.IsDraft.Should().BeTrue();
    }

    [Fact]
    public async Task ACancelStillUnreachableAtTheStopDeadline_IsSaidAndTheStopEnds()
    {
        git.PushFails = true;
        gitHub.StillRunning(3, "Changes");
        gitHub.CancelFails = ("error connecting to api.github.com", int.MaxValue);
        gitHub.FailureStep = TimeSpan.FromMinutes(5);

        (await LandAsync(timeoutMinutes: 1)).Should().Be(1);

        gitHub.IsDraft.Should().BeTrue();
        Lines.Should().ContainInOrder(
            "land: gh run cancel still failing; giving up",
            "land: ci run 3 could not be cancelled",
            "land: not merged, PR #7 is a draft again. Pushing feature failed.");
    }

    [Fact]
    public async Task AListGitHubRefuses_IsSaidAndTheOtherRunIsStillCancelled()
    {
        gitHub.PendingStep = TimeSpan.FromMinutes(1);
        gitHub.StillRunning(3, "Changes");
        gitHub.StillRunning(4, "Analyze (C#)");
        gitHub.RefusedStopList = 1;

        (await LandAsync(timeoutMinutes: 10)).Should().Be(1);

        Cancelled.Should().Equal("cancel 4");
        Lines.Should().ContainInOrder(
            "land: the ci runs could not be listed; cancel PR #7's unfinished runs by hand", "land: cancelled codeql run 4");
    }

    [Fact]
    public async Task ARefusedDoneAfterMasterMoved_CancelsARunStillGoingOnTheHead()
    {
        gitHub.MergeStates[0] = "BEHIND";
        gitHub.MergeStates.Add("CLEAN");
        gitHub.OnBehind = () =>
        {
            git.MasterAhead = true;
            gitHub.Body = DoneBody(Shas.Head0, "| pr-shape | MISSING | done | no Closes line |");
            gitHub.StillRunning(3, "Changes");
        };

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain("row pr-shape reads 'MISSING'");
        events.Should().ContainInOrder("draft", "cancel 3");
    }

    [Fact]
    public async Task APrThatStaysReady_HasNoRunCancelled()
    {
        gitHub.MergeRefused = true;
        gitHub.OnMerge = () => gitHub.Pending[2] = int.MaxValue;

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain("stays ready");
        Cancelled.Should().BeEmpty();
    }

    [Fact]
    public async Task APrClosedWhileCiRuns_HasNoRunCancelled()
    {
        gitHub.StillRunning(3, "Changes", ("Docs", "failure"));
        gitHub.ClosesOnView = true;

        (await LandAsync(timeoutMinutes: 1)).Should().Be(1);

        Output.Should().Contain("PR #7 is closed");
        Cancelled.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task ARunANewerOneReplaced_GivesWayToItThoughItsGateFailed(int looksBeforeItEnded)
    {
        gitHub.StillRunning(3, "Changes", ("Checks", "cancelled"), ("CI gate", "failure"));
        gitHub.Pending[3] = looksBeforeItEnded;
        gitHub.RunViews[3] = gitHub.RunViews[3] with { Conclusion = "cancelled" };
        gitHub.RunsLater["ci.yml"] = [Summary(3, "2026-11-13T10:00:03Z"), Summary(5, "2026-11-13T10:00:06Z")];
        gitHub.RunViews[5] = Run(5, "success", "Changes", "success", "2026-11-13T10:00:06Z");

        (await LandAsync(timeoutMinutes: 1)).Should().Be(0);
    }

    [Fact]
    public async Task ARunCancelledByANewerReadyRun_GivesWayToIt()
    {
        gitHub.RunViews[3] = Run(3, "cancelled", "Changes", "success", "2026-11-13T10:00:03Z");
        gitHub.RunsLater["ci.yml"] = [Summary(3, "2026-11-13T10:00:03Z"), Summary(5, "2026-11-13T10:00:06Z")];
        gitHub.RunViews[5] = Run(5, "success", "Changes", "success", "2026-11-13T10:00:06Z");

        (await LandAsync(timeoutMinutes: 1)).Should().Be(0);

        events.Should().ContainInOrder("run 3", "run 5", "run 5");
    }

    [Fact]
    public async Task AFailedJobOfTheRunThatReplacedAnother_NamesTheNewerRunToWaitFor()
    {
        gitHub.RunViews[3] = Run(3, "cancelled", "Changes", "success", "2026-11-13T10:00:03Z");
        gitHub.RunsLater["ci.yml"] = [Summary(3, "2026-11-13T10:00:03Z"), Summary(5, "2026-11-13T10:00:06Z")];
        gitHub.RunViews[5] = Run(5, "failure", "Changes", "success", "2026-11-13T10:00:06Z");
        gitHub.StillRunning(5, "Changes", ("Docs", "failure"));

        (await LandAsync(timeoutMinutes: 1)).Should().Be(4);

        Output.Should().Contain("gh run watch 5 ").And.NotContain("gh run watch 3 ");
        Cancelled.Should().BeEmpty();
    }

    [Fact]
    public async Task ACancelledRunWithNoNewerOne_IsNotMerged()
    {
        gitHub.RunViews[3] = Run(3, "cancelled", "Changes", "success", "2026-11-13T10:00:03Z");

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain("CI: cancelled https://ci/3");
        events.Should().NotContain(e => e.StartsWith("merge ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ANewerRunCreatedBeforeTheCancelledOne_IsNotTakenForIt()
    {
        gitHub.RunViews[3] = Run(3, "cancelled", "Changes", "success", "2026-11-13T10:00:03Z");
        gitHub.RunsLater["ci.yml"] = [Summary(3, "2026-11-13T10:00:03Z"), Summary(5, "2026-11-13T10:00:02Z")];
        gitHub.RunViews[5] = Run(5, "success", "Changes", "success", "2026-11-13T10:00:02Z");

        (await LandAsync()).Should().Be(1);

        events.Should().NotContain("run 5");
    }

    [Fact]
    public async Task WithNothingToPush_ThePrIsMadeADraftAndReadyAgainAndThatRunAwaited()
    {
        git.PushedAlready();

        (await LandAsync()).Should().Be(0);

        events.Should().ContainInOrder("draft", "ready", "run 3", $"merge {git.Head}");
        events.Should().NotContain(e => e.StartsWith("push", StringComparison.Ordinal));
        events.Should().NotContain("run 1", "a run created before the PR was ready again is a draft's");
    }

    [Fact]
    public async Task AReadyEventFromAnEarlierAttempt_IsNotTakenForThisOne()
    {
        Draft();
        git.PushedAlready();
        gitHub.NoReadyEvent = true;

        (await LandAsync()).Should().Be(1);

        Lines.Should().ContainInOrder(
            "land: its ready_for_review event never appeared",
            "land: not merged, PR #7 is a draft again. Its ready event could not be read.");
        events.TakeWhile(e => e != "draft").Should().NotContain(e => e.StartsWith("runs", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ci.yml")]
    [InlineData("codeql.yml")]
    public async Task ADraftRunThatNeverStartsOnThePushedHead_StopsItBeforeThePrIsReady(string workflow)
    {
        Draft();
        gitHub.DraftRuns[workflow].Clear();

        (await LandAsync()).Should().Be(1);

        Lines.Should().ContainInOrder(
            $"land: {workflow} never started on {git.Head}",
            "land: not merged, PR #7 is a draft again. Its draft runs on the pushed head never started.");
        events.Should().NotContain("ready");
        gitHub.IsDraft.Should().BeTrue();
    }

    [Theory]
    [InlineData("ci.yml")]
    [InlineData("codeql.yml")]
    public async Task ADraftRunListedLate_IsWaitedForBeforeThePrIsReady(string workflow)
    {
        Draft();
        gitHub.DraftRunsListedAfter[workflow] = 2;

        (await LandAsync(timeoutMinutes: 1)).Should().Be(0);

        events.TakeWhile(e => e != "ready").Count(e => e == $"runs {workflow} {git.Head}").Should().Be(3);
    }

    [Fact]
    public async Task ADraftRunCreatedInTheSecondThePrBecameReady_IsNotTakenForTheReadyRun()
    {
        Draft();
        foreach (var (workflow, id, rootJob) in new[] { ("ci.yml", 8, "Changes"), ("codeql.yml", 9, "Analyze (C#)") })
        {
            gitHub.DraftRuns[workflow] = [Summary(id, "2026-11-13T10:00:00Z")];
            gitHub.RunViews[id] = Run(id, "success", rootJob, "success", "2026-11-13T10:00:00Z");
            gitHub.RunsLater[workflow] = gitHub.Runs[workflow];
            gitHub.Runs[workflow] = [];
        }

        (await LandAsync(timeoutMinutes: 1)).Should().Be(0);

        events.Should().NotContain(["run 8", "run 9"]);
        events.Should().ContainInOrder("run 3", $"merge {git.Head}");
    }

    [Fact]
    public async Task ADraftWhoseConflictWasResolvedButNotPushed_IsLandedOnTheResolvedHead()
    {
        Draft();
        git.MasterAhead = false;
        git.Head = Shas.Of(3);
        git.History.Add(git.Head);
        gitHub.Body = DoneBody(git.Head, Done);

        (await LandAsync()).Should().Be(0);

        gitHub.RemoteAtReady.Should().Equal(Shas.Of(3));
        events.Should().Contain($"merge {Shas.Of(3)}");
    }

    [Fact]
    public async Task ADraftPrNeverPushed_IsPushedBeforeItIsMarkedReady()
    {
        Draft();
        git.Remote = null;

        (await LandAsync()).Should().Be(0);

        gitHub.RemoteAtReady.Should().Equal(git.Head);
    }

    [Fact]
    public async Task AnOutageLongerThanTheTimeout_DoesNotCountTowardsIt()
    {
        gitHub.FailureStep = TimeSpan.FromMinutes(30);
        gitHub.RunListFailures = 3;

        (await LandAsync(timeoutMinutes: 60)).Should().Be(0);
    }

    [Fact]
    public async Task AGhCallFailingForHours_IsRetriedUntilItAnswers()
    {
        gitHub.FailureStep = TimeSpan.FromHours(1);
        gitHub.RunListFailures = 10;

        (await LandAsync(timeoutMinutes: 60)).Should().Be(0);

        Lines.Count(line => line == "error connecting to api.github.com").Should().Be(10);
    }

    [Fact]
    public async Task AMachineAsleepDuringAPoll_DoesNotTimeOut()
    {
        gitHub.Pending[3] = 2;
        gitHub.JumpOnPending = TimeSpan.FromHours(3);

        (await LandAsync(timeoutMinutes: 10)).Should().Be(0);
    }

    [Fact]
    public async Task ARunStillGoingAtTheTimeout_IsNotMerged()
    {
        gitHub.Pending[3] = int.MaxValue;
        gitHub.PendingStep = TimeSpan.FromMinutes(1);

        (await LandAsync(timeoutMinutes: 10)).Should().Be(1);

        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. CI: timed-out 3. CodeQL: success https://ci/4");
        events.Count(e => e == "run 3").Should().Be(10, "each view takes a minute, and the tenth reaches the deadline");
    }

    [Fact]
    public async Task WaitsJustShortOfTheSlack_CountTowardsTheTimeout()
    {
        gitHub.Pending[3] = int.MaxValue;
        gitHub.PendingStep = TimeSpan.FromSeconds(120);

        (await LandAsync(timeoutMinutes: 10)).Should().Be(1);

        Output.Should().Contain("CI: timed-out 3");
    }

    [Fact]
    public async Task ARunThatNeverAppears_TimesOutWithNoRun()
    {
        gitHub.Runs["ci.yml"] = [];

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain("CI: timed-out no-run");
    }

    [Fact]
    public async Task ASignalDuringAnOutage_StopsAtOnceAndWithinTheStopDeadline()
    {
        gitHub.RunListFailures = int.MaxValue;
        gitHub.SignalOnFailure = true;

        (await LandAsync(timeoutMinutes: 60)).Should().Be(Dispatched.SignalCode);

        Lines.Should().ContainInOrder(
            "land: gh run list failed; trying again every 0s",
            "land: gh pr view failed; trying again every 0s",
            "land: gh pr view still failing; giving up",
            "land: gh pr ready still failing; giving up",
            "land: not merged, PR #7 could not be made a draft again. land.sh was stopped by a signal.");
        Lines.Count(line => line == "error connecting to api.github.com").Should().Be(6, "the second view comes at the stop deadline, and the draft and each workflow's runs are tried once");
    }

    [Fact]
    public async Task ASignalBeforeDoneIsAccepted_StopsWithThePrAsItWas()
    {
        await signal.CancelAsync();

        (await LandAsync()).Should().Be(Dispatched.SignalCode);

        Lines.Should().Equal("land: merged origin/master into feature", "land: stopped by a signal");
        events.Should().Equal("merged master");
    }

    [Fact]
    public async Task APrWithNoChecksReportedYet_WaitsForThem()
    {
        Draft();
        gitHub.NoChecksYet = true;

        (await LandAsync(timeoutMinutes: 1)).Should().Be(0);

        events.Count(e => e == "checks").Should().Be(2);
    }

    [Fact]
    public async Task ARequiredCheckStillPending_TimesOut()
    {
        gitHub.Checks.Add(new RequiredCheck("Slow", "pending"));

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. Required checks: required checks still pending at the timeout");
    }

    [Fact]
    public async Task AReadyPrWhoseHeadAlreadyPassed_IsMergedWithoutANewRun()
    {
        git.PushedAlready();
        gitHub.Passed();

        (await LandAsync()).Should().Be(0);

        events.Should().NotContain(["ready", "draft"]);
        events.Should().ContainInOrder("run 3", "run 4", $"merge {git.Head}");
        Output.Should().Contain($"land: PR #7 already passed CI at {git.Head}; merging");
    }

    [Theory]
    [InlineData("ci.yml", "Changes", "failure")]
    [InlineData("ci.yml", "Changes", null)]
    [InlineData("codeql.yml", "Analyze (C#)", "failure")]
    [InlineData("codeql.yml", "Analyze (C#)", "cancelled")]
    [InlineData("codeql.yml", "Analyze (C#)", null)]
    public async Task AHeadWhoseChecksPassedButItsNewestReadyRunDidNot_IsRunAgain(string workflow, string rootJob, string? conclusion)
    {
        git.PushedAlready();
        gitHub.Passed();
        gitHub.RunsLater[workflow] = gitHub.Runs[workflow];
        gitHub.Runs[workflow] = [Summary(5, "2026-11-13T09:00:00Z"), Summary(6, "2026-11-13T09:10:00Z")];
        gitHub.RunViews[5] = Run(5, "success", rootJob, "success", "2026-11-13T09:00:00Z");
        gitHub.RunViews[6] = Run(6, conclusion ?? "success", rootJob, "success", "2026-11-13T09:10:00Z");
        gitHub.Pending[6] = conclusion is null ? int.MaxValue : 0;

        (await LandAsync()).Should().Be(0);

        Output.Should().NotContain("already passed");
        events.Should().ContainInOrder("run 6", "draft", "ready", "run 3", "run 4", $"merge {git.Head}");
    }

    [Theory]
    [InlineData("ci.yml")]
    [InlineData("codeql.yml")]
    public async Task AHeadWhoseChecksPassedWithNoReadyRun_IsRunAgain(string workflow)
    {
        git.PushedAlready();
        gitHub.Passed();
        gitHub.RunsLater[workflow] = gitHub.Runs[workflow];
        gitHub.Runs[workflow] = [];

        (await LandAsync()).Should().Be(0);

        events.Should().ContainInOrder("draft", "ready", "run 3", $"merge {git.Head}");
    }

    [Theory]
    [InlineData("ci.yml")]
    [InlineData("codeql.yml")]
    public async Task APassedHeadWithANewerRunThatListsNoJobYet_IsRunAgain(string workflow)
    {
        git.PushedAlready();
        gitHub.Passed();
        gitHub.RunsLater[workflow] = [.. gitHub.Runs[workflow]];
        gitHub.Runs[workflow].Add(Summary(6, "2026-11-13T10:00:10Z"));
        gitHub.RunViews[6] = new WorkflowRun("queued", null, "https://ci/6", At("2026-11-13T10:00:10Z"), []);

        (await LandAsync()).Should().Be(0);

        Output.Should().NotContain("already passed");
        events.Should().ContainInOrder("run 6", "draft", "ready", "run 3", "run 4", $"merge {git.Head}");
    }

    [Theory]
    [InlineData(3, "ci.yml", "Changes")]
    [InlineData(4, "codeql.yml", "Analyze (C#)")]
    public async Task AStopWhoseHeadHasAFailedRun_MakesThePrADraft(long id, string workflow, string rootJob)
    {
        git.PushedAlready();
        gitHub.Passed();
        gitHub.MergeRefused = true;
        gitHub.OnMerge = () => gitHub.RunViews[id] = Run(id, "failure", rootJob, "success", "2026-11-13T10:00:04Z");

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. GitHub refused the merge (merge state CLEAN, gh's reason above).");
        events.Should().ContainInOrder($"merge {git.Head}", $"runs {workflow} {git.Head}", $"run {id}", "draft");
    }

    [Fact]
    public async Task ASignalWhileTheCodeQlRunGoesOnThoughEveryCheckPassed_MakesThePrADraftAndCancelsTheRun()
    {
        git.PushedAlready();
        gitHub.Passed();
        gitHub.MergeRefused = true;
        gitHub.OnMerge = () =>
        {
            gitHub.StillRunning(4, "Analyze (C#)");
            signal.Cancel();
        };

        (await LandAsync()).Should().Be(Dispatched.SignalCode);

        Lines.Should().EndWith("land: not merged, PR #7 is a draft again. land.sh was stopped by a signal.");
        Cancelled.Should().Equal("cancel 4");
    }

    [Theory]
    [InlineData("error connecting to api.github.com")]
    [InlineData("HTTP 403: Forbidden")]
    public async Task AStopThatCannotListTheRuns_MakesThePrADraft(string error)
    {
        gitHub.MergeRefused = true;
        gitHub.OnMerge = () => gitHub.RunListFailures = int.MaxValue;
        gitHub.FailureMessage = error;
        gitHub.FailureStep = TimeSpan.FromSeconds(60);

        (await LandAsync()).Should().Be(1);

        LastChange.Should().Be("draft");
        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. GitHub refused the merge (merge state CLEAN, gh's reason above).");
    }

    [Fact]
    public async Task AStopThatCannotReadTheNewestRun_DoesNotTakeAnOlderOneForIt()
    {
        gitHub.MergeRefused = true;
        gitHub.OnMerge = () =>
        {
            gitHub.Runs["codeql.yml"].Add(Summary(6, "2026-11-13T10:00:06Z"));
            gitHub.RefusedRunView = 6;
        };

        (await LandAsync()).Should().Be(1);

        events.Should().ContainInOrder("run 6", "draft");
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("fail")]
    [InlineData("cancel")]
    public async Task AHeadWithARequiredCheckThatDidNotPass_IsRunAgain(string bucket)
    {
        git.PushedAlready();
        gitHub.Passed(new RequiredCheck("Other", bucket));

        (await LandAsync()).Should().Be(0);

        events.Should().ContainInOrder("draft", "ready", "run 3");
    }

    [Fact]
    public async Task AHeadWithNoRequiredCheckReported_IsRunAgain()
    {
        git.PushedAlready();

        (await LandAsync()).Should().Be(0);

        events.Should().ContainInOrder("draft", "ready");
    }

    [Fact]
    public async Task AHeadWithOnlyOneRequiredCheckReported_IsRunAgain()
    {
        git.PushedAlready();
        gitHub.HeadChecks.Add(new RequiredCheck("CodeQL", "pass"));

        (await LandAsync()).Should().Be(0);

        events.Should().ContainInOrder("draft", "ready", "run 3");
    }

    [Fact]
    public async Task APassedHeadThatIsBehind_IsRunAgainBeforeItIsMerged()
    {
        git.PushedAlready();
        gitHub.Passed();
        gitHub.MergeStates.Clear();
        gitHub.MergeStates.AddRange(["BEHIND", "CLEAN"]);

        (await LandAsync()).Should().Be(0);

        events.Should().ContainInOrder("draft", "ready", "run 3", $"merge {git.Head}");
    }

    [Fact]
    public async Task ASignalBeforeTheNewRunOfAPassedHeadIsListed_MakesThePrADraft()
    {
        git.PushedAlready();
        gitHub.Passed();
        gitHub.MergeStates.Clear();
        gitHub.MergeStates.AddRange(["BEHIND", "CLEAN"]);
        gitHub.SignalOnReady = true;

        (await LandAsync()).Should().Be(Dispatched.SignalCode);

        Lines.Should().EndWith("land: not merged, PR #7 is a draft again. land.sh was stopped by a signal.");
        gitHub.IsDraft.Should().BeTrue();
    }

    [Fact]
    public async Task APassedHeadWithANewCommitToPush_IsNotMergedOnThatPass()
    {
        gitHub.Passed();

        (await LandAsync()).Should().Be(0);

        events.Should().Contain("run 3");
        Output.Should().NotContain("already passed");
    }

    [Fact]
    public async Task APassedDraftHead_IsRunAgain()
    {
        Draft();
        git.PushedAlready();
        gitHub.Passed();

        (await LandAsync()).Should().Be(0);

        events.Should().ContainInOrder("ready", "run 3");
        Output.Should().NotContain("already passed");
    }

    [Fact]
    public async Task APassedHeadWithMasterToMergeIn_IsRunAgain()
    {
        git.PushedAlready();
        git.MasterAhead = true;
        gitHub.Passed();

        (await LandAsync()).Should().Be(0);

        Output.Should().NotContain("already passed");
    }

    [Fact]
    public async Task AnOutageThatEndsBeforeTheTimeout_IsRiddenOutAndAnnounced()
    {
        gitHub.RunListFailures = 3;

        (await LandAsync(timeoutMinutes: 1)).Should().Be(0);

        Lines.Should().ContainInOrder(
            "error connecting to api.github.com",
            "land: gh run list failed; trying again every 0s",
            "land: gh run list answers again");
        Lines.Count(line => line.StartsWith("land: gh run list", StringComparison.Ordinal)).Should().Be(2);
    }

    [Fact]
    public async Task A5xxFromGitHub_IsRiddenOutLikeAnOutage()
    {
        gitHub.RunListFailures = 2;
        gitHub.FailureMessage = "HTTP 502: Bad Gateway (https://api.github.com/graphql)";

        (await LandAsync(timeoutMinutes: 1)).Should().Be(0);
    }

    [Fact]
    public async Task AGhFailureThatIsNotAnOutage_StopsAtOnceAndNamesIt()
    {
        gitHub.RunListFailures = 1;
        gitHub.FailureMessage = "HTTP 401: Bad credentials (https://api.github.com/graphql)";

        (await LandAsync(timeoutMinutes: 1)).Should().Be(1);

        Lines.Should().ContainInOrder(
            "HTTP 401: Bad credentials (https://api.github.com/graphql)",
            "land: not merged, PR #7 is a draft again. gh run list failed, and not for want of reaching GitHub (see above).");
        LastChange.Should().Be("draft");
    }

    [Fact]
    public async Task AFailingRequiredCheck_IsNotMergedAndNamed()
    {
        Draft();
        gitHub.Checks.Clear();
        gitHub.Checks.AddRange([new("CI gate", "pass"), new("CodeQL", "fail"), new("Other", "cancel"), new("Skipped", "skipping")]);

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith("land: not merged, PR #7 is a draft again. Required checks: CodeQL: fail; Other: cancel");
        events.Should().NotContain(e => e.StartsWith("merge ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AMergeRefusedBecauseMasterMoved_IsMadeOnceMasterIsMergedInAndCiRanAgain()
    {
        Draft();
        gitHub.MergeStates.Clear();
        gitHub.MergeStates.AddRange(["BEHIND", "CLEAN"]);
        MasterMovesWhenBehind();

        (await LandAsync()).Should().Be(0);

        Lines.Should().ContainInOrder(
            "land: master moved while CI ran; merging it in and running CI again",
            "land: pushed feature",
            "land: merged PR #7");
        events.Count(e => e.StartsWith("merge ", StringComparison.Ordinal)).Should().Be(2);
        events.Should().ContainInOrder("run 3", "run 3", $"merge {git.Head}");
        git.Remote.Should().Be(Shas.Of(102), "the merged head holds master as it was after CI");
    }

    [Fact]
    public async Task MasterMovingDuringCiIntoAConflict_StopsAndThePrIsADraftAgain()
    {
        Draft();
        gitHub.MergeStates[0] = "BEHIND";
        gitHub.OnBehind = () => git.Conflicts = true;

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain("merging origin/master failed");
        events.Should().ContainInOrder("merge aborted", "view", "draft");
        LastChange.Should().Be("draft");
    }

    [Fact]
    public async Task ARefusedDoneOnTheFirstRound_ChangesNothingOnGitHub()
    {
        Draft();
        gitHub.Body = DoneBody(Shas.Head0, "| adr-0005-row | MISSING | — | src/A.cs:4 |");

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(
            "land: not landing PR #7: ## Done row adr-0005-row reads 'MISSING', not DONE (.claude/docs/definition-of-done.md)");
        events.Should().NotContain(["ready", "draft"]);
        events.Should().NotContain(e => e.StartsWith("push", StringComparison.Ordinal));
        git.Remote.Should().Be(Shas.Head0);
    }

    [Fact]
    public async Task AReviewedCommitNotOnTheBranch_IsRefused()
    {
        gitHub.Body = DoneBody(Shas.Of(9), Done);

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain($"the reviewed commit {Shas.Of(9)} is not an ancestor of HEAD");
    }

    [Fact]
    public async Task CommitsAfterTheReviewedOne_AreRefusedAndAskForAnotherReview()
    {
        git.CommitsAfter.AddRange(["abc1234 fix after the review", "def5678 another"]);

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(
            "land: not landing PR #7: commits other than merges follow the reviewed one: abc1234 fix after the review; def5678 another; run the dod-reviewer again (.claude/docs/definition-of-done.md)");
        events.Should().NotContain(e => e.StartsWith("push", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OnlyMasterMergedInAfterTheReviewedCommit_IsLanded()
    {
        git.PushedAlready();

        (await LandAsync()).Should().Be(0);
    }

    [Fact]
    public async Task AConflictResolvedAfterTheReviewedCommit_IsRefusedNamingTheMerges()
    {
        Draft();
        git.ResolvedMerges = ["abc1234", "def5678"];

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(
            "land: not landing PR #7: merges after the reviewed commit differ from git's own (scripts/merge-review.sh prints them): abc1234, def5678; run the dod-reviewer again (.claude/docs/definition-of-done.md)");
        events.Should().NotContain("ready");
    }

    [Fact]
    public async Task AMergeReviewFailure_IsRefusedWithItsReason()
    {
        git.ResolvedMerges = null;

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain(
            "scripts/merge-review.sh --resolved failed (above), so the merges after the reviewed commit are unchecked");
    }

    [Fact]
    public async Task AChangeGitCannotList_StopsWithWhatGitSaidAndLeavesThePrAsItIs()
    {
        git.ChangeUnlisted = true;

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith("land: git rev-list failed: fatal: bad revision");
        events.Should().NotContain(["view", "draft"]);
        Cancelled.Should().BeEmpty();
    }

    [Fact]
    public async Task TheBody_IsReadBeforeThePrIsMarkedReadyAndAgainBeforeTheMerge()
    {
        Draft();

        (await LandAsync()).Should().Be(0);

        events.Should().ContainInOrder("body", "ready", "body", $"merge {git.Head}");
    }

    [Fact]
    public async Task ABodyEditedToMissingWhileMasterMoved_IsRefusedOnTheNextRound()
    {
        Draft();
        gitHub.MergeStates.Clear();
        gitHub.MergeStates.AddRange(["BEHIND", "CLEAN"]);
        MasterMovesWhenBehind();
        gitHub.OnBehind += () => gitHub.Body = DoneBody(Shas.Head0, "| pr-shape | MISSING | done | the body has no Closes line |");

        (await LandAsync()).Should().Be(1);

        Lines.Should().EndWith(
            "land: not merged, PR #7 is a draft again. ## Done row pr-shape reads 'MISSING', not DONE (.claude/docs/definition-of-done.md)");
        events.Count(e => e.StartsWith("merge ", StringComparison.Ordinal)).Should().Be(1);
        LastChange.Should().Be("draft");
    }

    [Fact]
    public async Task ABodyEditedToMissingWhileCiRan_IsNotMerged()
    {
        Draft();
        gitHub.BodyLater = DoneBody(Shas.Head0, "| pr-shape | MISSING | done | the body has no Closes line |");

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain("row pr-shape reads 'MISSING'").And.Contain("stays ready");
        events.Should().NotContain(e => e.StartsWith("merge 0", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AHeadThatAlreadyPassed_IsNotMergedWhenItsBodyWasEditedToMissing()
    {
        git.PushedAlready();
        gitHub.Passed();
        gitHub.BodyLater = DoneBody(Shas.Head0, "| pr-shape | MISSING | done | the body has no Closes line |");

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain("row pr-shape reads 'MISSING'");
        events.Should().NotContain(e => e.StartsWith("merge 0", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACheckoutThatIsTheMainOne_IsNotRemoved()
    {
        git.TopLevel = "/repo";

        (await LandAsync()).Should().Be(0);

        events.Should().NotContain(e => e.StartsWith("enter", StringComparison.Ordinal)
            || e.StartsWith("remove", StringComparison.Ordinal)
            || e.StartsWith("delete", StringComparison.Ordinal));
        events.Should().Contain("prune from /repo");
    }

    public static TheoryData<string, string> CleanUpFailures => new()
    {
        { nameof(FakeGit.TopLevelFails), "merged PR #7, but cannot find the worktree to remove" },
        { nameof(FakeGit.MainCheckoutFails), "merged PR #7, but cannot reach the main checkout to clean up" },
        { nameof(FakeGit.RemoveFails), "merged PR #7, but removing /repo/.claude/worktrees/feature failed" },
        { nameof(FakeGit.DeleteFails), "merged PR #7, but deleting branch feature failed" },
        { nameof(FakeGit.PruneFails), "merged PR #7 and removed /repo/.claude/worktrees/feature, but git fetch --prune failed" },
    };

    [Theory]
    [MemberData(nameof(CleanUpFailures))]
    public async Task AFailedCleanUp_ExitsThree(string failure, string message)
    {
        typeof(FakeGit).GetProperty(failure)!.SetValue(git, true);

        (await LandAsync()).Should().Be(3);

        Lines.Should().EndWith($"land: {message}");
    }

    [Theory]
    [MemberData(nameof(CleanUpFailures))]
    public async Task AFailedCleanUpDuringASignal_StillExitsThree(string failure, string message)
    {
        typeof(FakeGit).GetProperty(failure)!.SetValue(git, true);
        git.CleaningUp = signal.Cancel;

        (await LandAsync()).Should().Be(3);

        Lines.Should().EndWith($"land: {message}");
    }

    private void PollEvery(int seconds) => environment["LAND_POLL_SECONDS"] = $"{seconds}";

    private Task<int> WatchLandingAsync(int timeoutMinutes = 0, int mergeSeconds = 0)
    {
        var landing = LandAsync(timeoutMinutes, mergeSeconds);
        timeline.Watch(landing);
        return landing;
    }

    private async Task PollsAsync(int count)
    {
        var poll = TimeSpan.FromSeconds(30);
        for (var i = 0; i < count; i++)
        {
            await timeline.ExpectAsync(new TimerArmed(poll));
            timeline.Clock.Advance(poll);
            await timeline.ExpectAsync(new TimerFired(poll));
        }
    }

    [Fact]
    public async Task AReadyRunFound_IsFollowedOnceItIsNoLongerListed()
    {
        gitHub.Pending[3] = 2;
        gitHub.RunsLater["ci.yml"] = [];

        (await LandAsync(timeoutMinutes: 1)).Should().Be(0);
    }

    [Fact]
    public async Task OnlyFinishedJobsThatRan_AreAnnounced()
    {
        gitHub.RunViews[3] = gitHub.RunViews[3] with
        {
            Jobs = [new("Build", "in_progress", null), new("Changes", "completed", "success"), new("Lint", "completed", "skipped")],
        };

        (await LandAsync()).Should().Be(0);

        Lines.Should().Contain("land: ci: Changes: success");
        events.Should().NotContain("run 1", "run 3's Changes job ran, among others");
        Lines.Should().NotContain(line => line.StartsWith("land: ci: Build", StringComparison.Ordinal) || line.StartsWith("land: ci: Lint", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARunWithNoConclusion_IsNotMerged()
    {
        gitHub.RunViews[3] = gitHub.RunViews[3] with { Conclusion = null };

        (await LandAsync()).Should().Be(1);

        Output.Should().Contain("CI: null https://ci/3");
    }

    [Fact]
    public async Task ARunCreatedAsThePrWasMarkedReady_IsItsReadyRun()
    {
        git.PushedAlready();
        gitHub.Runs["ci.yml"] = [Summary(3, "2026-11-13T10:00:00Z")];
        gitHub.Runs["codeql.yml"] = [Summary(4, "2026-11-13T10:00:00Z")];

        (await LandAsync()).Should().Be(0);
    }

    [Fact]
    public async Task APassedHeadReachedByMergingMaster_IsRunAgain()
    {
        git.Remote = Shas.Of(101);
        gitHub.Passed();

        (await LandAsync()).Should().Be(0);

        events.Should().ContainInOrder("draft", "ready", "run 3");
        Output.Should().NotContain("already passed");
    }

    [Fact]
    public async Task AMergeCallThatHangsWithoutMerging_IsTriedAgainAsUnreachable()
    {
        gitHub.MergeHangsUnmerged = 1;
        var landing = WatchLandingAsync(mergeSeconds: 300);

        await timeline.ExpectAsync(new TimerArmed(TimeSpan.FromSeconds(120)), new Called("merge hangs"));
        timeline.Clock.Advance(TimeSpan.FromSeconds(120));

        await timeline.ExpectAsync(
            new TimerFired(TimeSpan.FromSeconds(120)), new TimerArmed(TimeSpan.FromSeconds(120)), new Finished(TaskStatus.RanToCompletion));
        (await landing).Should().Be(0);
        Lines.Should().ContainInOrder(
            "land: gh pr merge did not return within 120s",
            "land: gh pr merge could not reach GitHub; trying again every 0s",
            "land: merged PR #7");
    }

    [Fact]
    public async Task AMergeCallStillHangingWhenTheWindowEnds_StopsAsUnreachable()
    {
        gitHub.MergeHangsUnmerged = 1;
        var landing = WatchLandingAsync();

        await timeline.ExpectAsync(new TimerArmed(TimeSpan.FromSeconds(120)), new Called("merge hangs"));
        timeline.Clock.Advance(TimeSpan.FromSeconds(120));

        await timeline.ExpectAsync(new TimerFired(TimeSpan.FromSeconds(120)), new Finished(TaskStatus.RanToCompletion));
        (await landing).Should().Be(1);
        Lines.Should().ContainInOrder(
            "land: gh pr merge did not return within 120s",
            "land: not merged, PR #7 stays ready: every check passed; run land.sh again. gh pr merge could not reach GitHub within 0s (gh's reason above).");
    }

    [Fact]
    public async Task AFailureWhilePuttingThePrBackToDraft_IsSaid()
    {
        gitHub.RunListFailures = 1;
        gitHub.FailureMessage = "HTTP 401: Bad credentials";
        gitHub.BreakAfterRunListFailure = true;

        (await LandAsync()).Should().Be(1);

        Lines.Should().ContainInOrder(
            "land: not merged, PR #7 could not be made a draft again. gh run list failed, and not for want of reaching GitHub (see above).");
        Lines.Count(line => line == "HTTP 401: Bad credentials").Should().Be(5);
        Lines.Should().Contain("land: the ci runs could not be listed; cancel PR #7's unfinished runs by hand");
    }

    [Fact]
    public async Task ARefusedMerge_IsTriedAgainAfterOnePoll()
    {
        PollEvery(30);
        gitHub.MergeRefusals = 1;
        gitHub.MergeStates[0] = "BLOCKED";
        var landing = WatchLandingAsync(mergeSeconds: 300);

        await timeline.ExpectAsync(new TimerArmed(TimeSpan.FromSeconds(120)));
        await PollsAsync(1);

        await timeline.ExpectAsync(new TimerArmed(TimeSpan.FromSeconds(120)), new Finished(TaskStatus.RanToCompletion));
        (await landing).Should().Be(0);
    }

    [Fact]
    public async Task AFailedGhCall_IsTriedAgainAfterOnePoll()
    {
        PollEvery(30);
        gitHub.RunListFailures = 1;
        var landing = WatchLandingAsync(timeoutMinutes: 10);

        await PollsAsync(1);

        await timeline.ExpectAsync(new TimerArmed(TimeSpan.FromSeconds(120)), new Finished(TaskStatus.RanToCompletion));
        (await landing).Should().Be(0);
    }

    [Fact]
    public async Task ARunStillGoing_IsCheckedEachPollUntilTheDeadlineTheSlackMovedOut()
    {
        PollEvery(30);
        gitHub.Pending[3] = int.MaxValue;
        gitHub.PendingStep = TimeSpan.FromSeconds(100);
        var landing = WatchLandingAsync(timeoutMinutes: 10);

        await PollsAsync(4);

        await timeline.ExpectAsync(new Finished(TaskStatus.RanToCompletion));
        (await landing).Should().Be(1);
        Output.Should().Contain("CI: timed-out 3");
    }
}
