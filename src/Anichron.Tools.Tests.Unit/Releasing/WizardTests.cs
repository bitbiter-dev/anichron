using Anichron.Testing.Time;
using Anichron.Tools.Releasing;
using Anichron.Tools.Tests.Unit.Terminal;
using static Anichron.Tools.Tests.Unit.Releasing.FakeRepository;

namespace Anichron.Tools.Tests.Unit.Releasing;

public sealed class WizardTests : IAsyncDisposable
{
    private const string Alpha2 = "v1.0.0-alpha.2";
    private const string FirstVersion = "1\n";
    private const string SecondVersion = "2\n";
    private const string Preselected = "\n";
    private const string Works = "y";
    private const string Sign = "\n";
    private const string NoNote = "n";
    private const string Publish = "\n";
    private const string Stopped = "\nStopped. scripts/release-wizard.sh goes on from here.\n";

    private readonly ScratchDirectory home = new(Path.GetTempPath(), "release-");
    private readonly FakeRepository repository = new();
    private readonly Timeline timeline = new();
    private string output = "";

    public WizardTests()
    {
        timeline.Clock.SetUtcNow(new DateTimeOffset(2026, 3, 1, 10, 5, 0, TimeSpan.Zero));
        Signers("hardware namespaces=\"git\" sk-ssh-ed25519@openssh.com AAAAhard mira");
        Key("id_hardware", "sk-ssh-ed25519@openssh.com AAAAhard mira");
    }

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        home.Dispose();
    }

    private async Task PollAsync(int times)
    {
        for (var i = 0; i < times; i++)
        {
            await timeline.ExpectAsync(new TimerArmed(Publication.Poll));
            timeline.Clock.Advance(Publication.Poll);
            await timeline.ExpectAsync(new TimerFired(Publication.Poll));
        }
    }

    private void Signers(params string[] lines) => repository.DefaultSigners = $"# keys\n{string.Join('\n', lines)}\n";

    private string SshFolder => Path.Combine(home.Path, ".ssh");

    private void Key(string name, string text)
    {
        Directory.CreateDirectory(SshFolder);
        File.WriteAllText(Path.Combine(SshFolder, $"{name}.pub"), text + "\n");
    }

    private Task<int> RunAsync(params object[] keys) => RunSignalledAsync(timeline.Lifetime, keys);

    private async Task<int> RunSignalledAsync(CancellationToken signal, params object[] keys)
    {
        await using var writer = new StringWriter();
        var seams = new ReleaseSeams(new ScriptedKeys(keys), writer, repository, repository, repository, timeline.Clock);
        var code = await Dispatched.RunAsync(
            "release-wizard", ct => Wizard.RunAsync(home.Path, seams, ct), writer, signal);
        output = writer.ToString().ReplaceLineEndings("\n");
        return code;
    }

    private void Interrupted(ReleaseRecord record) => repository.Records.Add(new RecordIssue(7, Url, record.Render()));

    private static ReleaseRecord Release(string tag = Alpha2, int commit = 2) => new(tag, Sha(commit), $"change {commit}");

    private static StackResult Passed => new(DateTimeOffset.UnixEpoch, null, "api@sha256:1");

    [Fact]
    public async Task ARelease_GoesFromTheVersionToThePublishedRelease()
    {
        (await RunAsync(FirstVersion, Preselected, Works, Sign, NoNote, Publish)).Should().Be(0);

        repository.Changes.Should().Equal(
            $"open Release {Alpha2}", "start sha-002", "stop", $"sign {Alpha2} {Sha(2)}", $"push {Alpha2}", $"publish {Alpha2}", "close 7");
        repository.Notes.Should().Be("A dry run of the release path, not for use. Run `edge` until v1.0.0-beta.1.\n\n## What's Changed\n");
        repository.SignedWith.Should().Be(new SigningKey("hardware", Path.Combine(SshFolder, "id_hardware.pub")));
        output.Should().Be(
            $"""
              1 v1.0.0-alpha.2  another dry run of the release path, not for use
              2 v1.0.0-beta.1  the first beta
            Which version? Reading master's commits, their images and their reports.
              1 c1 change 1
              2 c2 change 2  (passed on the floor simulator)
              3 c3 change 3  (passed on the floor simulator)
              4 c4 change 4
              5 c5 change 5
              6 c6 change 6
              7 c7 change 7
              8 c8 change 8
              9 c9 change 9
              10 c10 change 10
            Which commit? [2] {Url} keeps this release's answers.
            Checking the prerequisites:
              on master, CI gate passed, images published, version free
              every blocking check passed on the floor simulator
            Starting the images at sha-002, as a self-hoster runs them:
            Sign in there and set a new password. Its photos were taken in June: open a June day from the recent days, then a photo.
            If Safari doesn't stay signed in on http://localhost, use Chrome or Firefox.
            Does it work? y yes  n no, fail the release  q stop> y
            The stack is gone.
            {Alpha2} goes on {Sha(2)} change 2, signed with the hardware key. Pushing it can't be undone.
            Enter sign and push  q stop> 
            Touch the key when it asks.
            Pushed {Alpha2}.
            What a self-hoster configures hasn't changed since v1.0.0-alpha.1.
            Does an upgrade need an upgrade note (ADR 0022)? w write it  n none needed  q stop> n
            Above the generated notes:

            A dry run of the release path, not for use. Run `edge` until v1.0.0-beta.1.

            Enter publish {Alpha2}  e answer again  q stop> 
            Published {Alpha2}: https://github.test/{Alpha2}
            {Alpha2} is released, and {Url} is closed.

            """);
    }

    [Fact]
    public async Task TheIssue_ShowsWhatWasAnswered()
    {
        await RunAsync(FirstVersion, Preselected, Works, Sign, NoNote, Publish);

        repository.LastBody.Should().EndWith(
            $"""

            `scripts/release-wizard.sh` writes this issue and reads it to go on with an interrupted release. Close it to give the release up.

            - **Commit:** {Sha(2)} change 2
            - **On master, `CI gate` passed, images published, version free:** 2026-03-01 10:05 UTC
            - **Floor simulator:** every blocking check passed
            - **Stack check:** passed, 2026-03-01 10:05 UTC
            - **Upgrade note:** none needed

            """);
    }

    [Fact]
    public async Task WithoutTheRuleset_ItRefuses()
    {
        repository.Rulesets.Clear();
        repository.Rulesets.Add(Protection with { Enforcement = "evaluate" });

        (await RunAsync(FirstVersion)).Should().Be(1);

        output.Should().Be("release-wizard: no active ruleset lets only the repository's admins create, move and delete v* tags (ADR 0030)\n");
    }

    [Fact]
    public async Task OneProtectingRulesetOfMany_IsEnough()
    {
        repository.Rulesets.Insert(0, new TagRuleset("tag", "disabled"));

        await RunAsync();

        output.Should().Contain("Which version?").And.EndWith(Stopped);
    }

    [Fact]
    public async Task MoreThanOneOpenRelease_StopsIt()
    {
        Interrupted(Release());
        repository.Records.Add(new RecordIssue(8, "https://github.test/issues/8", ""));

        (await RunAsync()).Should().Be(1);

        output.Should().Be($"release-wizard: more than one release is open; close all but one: {Url} https://github.test/issues/8\n");
    }

    [Fact]
    public async Task WhenMasterCannotBeFetched_ItStops()
    {
        repository.Fetches = false;

        (await RunAsync()).Should().Be(1);

        output.Should().Be("release-wizard: cannot fetch master\n");
    }

    [Fact]
    public async Task WithoutAKeyOfThisMachine_ItStops_BeforeTheChecks()
    {
        Signers("hardware namespaces=\"git\" sk-ssh-ed25519@openssh.com AAAAother mira");

        (await RunAsync(FirstVersion, Preselected)).Should().Be(1);

        output.Should().EndWith($"release-wizard: no key that {Sha(2)} lists in .github/release-signers has its .pub file in {SshFolder}\n")
            .And.NotContain("Checking the prerequisites");
    }

    [Theory]
    [InlineData("# none yet\n")]
    [InlineData(null)]
    public async Task TheCommitsOwnKeys_Count_AsItsWorkflowReadsThem(string? signers)
    {
        repository.Signers[Sha(2)] = signers;

        (await RunAsync(FirstVersion, Preselected)).Should().Be(1);

        output.Should().Contain($"no key that {Sha(2)} lists");
    }

    [Fact]
    public async Task OnlyCommitsWithPublishedImages_AreOffered()
    {
        repository.Unpublished.UnionWith([Sha(1), Sha(2)]);

        await RunAsync(FirstVersion, Preselected);

        output.Should().Contain("  1 c3 change 3  (passed on the floor simulator)\n  2 c4 change 4\n").And.Contain("Which commit? [1] ")
            .And.Contain($"Left out, as their images can't be released:\n  - c1 change 1: no image of {Sha(1)}\n  - c2 change 2: no image of {Sha(2)}\n  1 c3");
        repository.Record.Commit.Should().Be(Sha(3));
    }

    [Fact]
    public async Task ACommitBeyondTheLastTen_IsOffered_WhenItPassedOnTheFloorSimulator()
    {
        repository.Floor.Clear();
        repository.Floor.AddRange([new(Sha(1), ["a"], []), new(Sha(12), [], []), new(Sha(500), [], [])]);

        await RunAsync(FirstVersion, Preselected);

        output.Should().Contain("  10 c10 change 10\n  11 c12 change 12  (passed on the floor simulator)\nWhich commit? [11] ")
            .And.Contain("  1 c1 change 1\n").And.NotContain("c11 ");
        repository.Record.Commit.Should().Be(Sha(12));
    }

    [Fact]
    public async Task WithoutAPassedCommit_NoneIsPreselected()
    {
        repository.Floor.Clear();

        await RunAsync(FirstVersion, "\n", "4\n");

        output.Should().Contain("Which commit? Which commit? ");
        repository.Record.Commit.Should().Be(Sha(4));
    }

    [Fact]
    public async Task WithoutAnyPublishedCommit_ItStops()
    {
        repository.Unpublished.UnionWith(repository.Commits.Select(commit => commit.Sha));

        (await RunAsync(FirstVersion)).Should().Be(1);

        output.Should().EndWith($"release-wizard: none of master's last commits has its images published: no image of {Sha(1)}\n");
    }

    [Fact]
    public async Task WithoutAnyCommit_ItStops()
    {
        repository.Commits.Clear();

        (await RunAsync(FirstVersion)).Should().Be(1);
    }

    [Fact]
    public async Task WhatCannotBeOverridden_IsNamedAtOnce_AndTheIssueStaysOpen()
    {
        repository.OffMaster.Add(Sha(2));
        repository.Gate = new GateCheck("completed", "failure", null);
        repository.VersionTaken = "1.0.0-alpha.2";
        repository.Draft(Alpha2);

        (await RunAsync(FirstVersion, Preselected)).Should().Be(1);

        output.Should().EndWith(
            $"""
            Checking the prerequisites:
              - {Sha(2)} is not on master
              - CI gate has not passed on {Sha(2)}
              - {Alpha2} already has a release, without a tag: https://github.test/{Alpha2}
              - 1.0.0-alpha.2 is taken
            release-wizard: {Alpha2} can't be released yet (above): run this again once that is solved, or close {Url} to give it up

            """);
        repository.Changes.Should().Equal($"open Release {Alpha2}");
        repository.Record.Checked.Should().BeNull();
    }

    [Theory]
    [InlineData("in_progress", null)]
    [InlineData(null, null)]
    public async Task AGateThatHasNotPassedYet_Blocks(string? status, string? conclusion)
    {
        repository.Gate = status is null ? null : new GateCheck(status, conclusion, null);

        (await RunAsync(FirstVersion, Preselected)).Should().Be(1);

        output.Should().Contain("prerequisites:\n  - CI gate has not passed on").And.NotContain("Starting the images");
    }

    [Fact]
    public async Task TheFirstBeta_NeedsNoOpenAlphaIssue()
    {
        await RunAsync(SecondVersion, Preselected);

        output.Should().Contain("version free\n  no open alpha issue\n  every blocking");
        repository.LastBody.Should().Contain("- **No open `alpha` issue:** none was open\n");
    }

    [Fact]
    public async Task OpenGateIssues_AreListed_AndTakeAReason_KeptInTheIssue()
    {
        repository.OpenIssues["alpha"] = [new(12, "Broken door"), new(13, "Loose hinge")];

        await RunAsync(SecondVersion, Preselected, " It can wait \n");

        output.Should().Contain(
            "  open alpha issues:\n    #12 Broken door\n    #13 Loose hinge\nWhy release anyway? It is public, in the release's issue. Nothing stops here: ");
        repository.LastBody.Should().Contain("- **No open `alpha` issue:** released anyway: It can wait\n  - #12 Broken door\n  - #13 Loose hinge\n");
        repository.Changes.Should().Contain("start sha-002");
    }

    [Fact]
    public async Task WithoutAReason_ItStops_AndNothingIsKept()
    {
        repository.OpenIssues["alpha"] = [new(12, "Broken door")];

        (await RunAsync(SecondVersion, Preselected, "  \n")).Should().Be(0);

        output.Should().EndWith(Stopped);
        repository.Record.Gate.Should().BeNull();
        repository.LastBody.Should().Contain("- **No open `alpha` issue:** not yet\n").And.Contain("- **Floor simulator:** not yet\n");
        repository.Changes.Should().Equal("open Release v1.0.0-beta.1");
    }

    [Fact]
    public async Task AnotherAlpha_HasNoGate()
    {
        repository.OpenIssues["alpha"] = [new(12, "Broken door")];

        await RunAsync(FirstVersion, Preselected);

        output.Should().NotContain("alpha issue");
    }

    [Fact]
    public async Task TheFirstStableRelease_NeedsNoOpenBetaIssue_AndTheMaintainersWord()
    {
        repository.Tags["v1.0.0-beta.3"] = Sha(901);
        repository.OpenIssues["beta"] = [new(14, "Slow start")];

        await RunAsync(SecondVersion, Preselected, "fine\n", "yy");

        output.Should().Contain("  2 v1.0.0  the stable release\n")
            .And.Contain("Did every beta upgrade keep ADR 0022's data promise? y yes  n no  q stop> y\nIs no data-loss or privacy bug open? y yes  n no  q stop> y\n");
        repository.Record.PromiseKept.Should().BeTrue();
        repository.LastBody.Should().Contain("- **No open `beta` issue:** released anyway: fine\n")
            .And.Contain("- **Every beta kept the data promise, and no data-loss or privacy bug is open:** yes\n");
    }

    [Theory]
    [InlineData("n")]
    [InlineData("yn")]
    public async Task TheFirstStableRelease_WaitsForABrokenPromise(string answers)
    {
        repository.Tags["v1.0.0-beta.3"] = Sha(901);

        (await RunAsync(SecondVersion, Preselected, answers)).Should().Be(1);

        output.Should().EndWith("release-wizard: v1.0.0 has to wait for that\n");
        repository.LastBody.Should().Contain("privacy bug is open:** not yet\n");
    }

    [Fact]
    public async Task ACommitWithoutAFloorReport_TakesAReason()
    {
        await RunAsync(FirstVersion, "4\n", "no simulator yet\n");

        output.Should().Contain("  floor simulator: no finished report on this commit\nWhy release anyway?");
        repository.LastBody.Should().Contain("- **Floor simulator:** no finished report on this commit; released anyway: no simulator yet\n");
        repository.Changes.Should().Contain("start sha-004");
    }

    [Fact]
    public async Task AFloorReportWithAnIssueOrAGap_ShowsBoth_AndTakesAReason()
    {
        repository.Floor[1] = new FloorReport(Sha(2), ["home.scroll"], ["session.a", "session.b"]);

        await RunAsync(FirstVersion, "2\n", "seen\n");

        output.Should().Contain("  floor simulator: an issue in home.scroll; no answer to session.a, session.b\n");
        repository.Record.Floor!.Reason.Should().Be("seen");
    }

    [Fact]
    public async Task AnInterruptedRelease_ChecksAgain_ButAsksNothingAgain()
    {
        repository.Tags["v1.0.0-beta.3"] = Sha(901);
        repository.OpenIssues["beta"] = [new(14, "Slow start")];
        Interrupted(Release("v1.0.0", commit: 4) with
        {
            Gate = new GateOverride([new(14, "Slow start")], "fine"),
            Floor = new FloorOverride(null, "none yet"),
            PromiseKept = true,
            Stack = Passed,
        });

        (await RunAsync(Sign, NoNote, Publish)).Should().Be(0);

        output.Should().StartWith($"Going on with v1.0.0 on {Sha(4)} change 4: {Url}\nChecking the prerequisites:\n")
            .And.Contain("#14 Slow start").And.NotContain("Why release anyway").And.NotContain("Did every beta");
        repository.Changes.Should().Equal($"sign v1.0.0 {Sha(4)}", "push v1.0.0", "publish v1.0.0", "close 7");
        repository.Notes.Should().Be("## What's Changed\n");
        output.Should().Contain("The notes stay as GitHub generated them.\n");
    }

    [Fact]
    public async Task AnInterruptedRelease_StillStopsAtWhatCannotBeOverridden()
    {
        Interrupted(Release() with { Stack = Passed });
        repository.Gate = null;

        (await RunAsync(Sign)).Should().Be(1);

        repository.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task AnIssueItCannotRead_StopsIt()
    {
        repository.Records.Add(new RecordIssue(7, Url, "by hand"));

        (await RunAsync()).Should().Be(1);

        output.Should().Be($"release-wizard: cannot read the release in {Url}: close it to start anew\n");
    }

    [Fact]
    public async Task ATagOnAnotherCommit_StopsIt()
    {
        Interrupted(Release());
        repository.Tags[Alpha2] = Sha(5);

        (await RunAsync()).Should().Be(1);

        output.Should().EndWith($"release-wizard: {Alpha2} is on {Sha(5)}, but {Url} is for {Sha(2)}\n");
    }

    [Fact]
    public async Task APublishedRelease_OnlyClosesItsIssue()
    {
        Interrupted(Release() with { Stack = Passed, Note = new UpgradeNote(null) });
        repository.Tags[Alpha2] = Sha(2);
        repository.Draft(Alpha2);
        repository.Releases[Alpha2] = repository.Releases[Alpha2] with { IsDraft = false };

        (await RunAsync()).Should().Be(0);

        repository.Changes.Should().Equal("close 7");
    }

    [Fact]
    public async Task ADraftWithItsNoteAnswered_AsksOnlyToPublish()
    {
        Interrupted(Release() with { Note = new UpgradeNote("Set `X`.") });
        repository.Tags[Alpha2] = Sha(2);
        repository.Draft(Alpha2);

        (await RunAsync(Publish)).Should().Be(0);

        output.Should().NotContain("upgrade need").And.NotContain("Checking").And.NotContain("Waiting");
        repository.Notes.Should().Be(
            "A dry run of the release path, not for use. Run `edge` until v1.0.0-beta.1.\n\n## Upgrade note\n\nSet `X`.\n\n## What's Changed\n");
        repository.Changes.Should().Equal($"publish {Alpha2}", "close 7");
    }

    [Fact]
    public async Task AStackThatDoesNotWork_ClosesTheRelease_AndIsRemoved()
    {
        (await RunAsync(FirstVersion, Preselected, "n", "No photos\n")).Should().Be(1);

        output.Should().Contain("What is wrong? It is public, in the release's issue: ")
            .And.EndWith($"release-wizard: the stack check failed, so {Url} is closed; the next run starts a new release\n");
        repository.Changes.Should().Equal($"open Release {Alpha2}", "start sha-002", "stop", "give up 7");
        repository.LastBody.Should().Contain("- **Stack check:** failed, 2026-03-01 10:05 UTC: No photos\n");
    }

    [Fact]
    public async Task AFailedStackCheckWhoseIssueStayedOpen_IsClosedByTheNextRun()
    {
        Interrupted(Release() with { Stack = Passed with { Problem = "No photos" } });

        (await RunAsync()).Should().Be(1);

        repository.Changes.Should().Equal("give up 7");
    }

    [Fact]
    public async Task AStackThatDoesNotStart_IsTriedAgain()
    {
        repository.Starts.Enqueue(false);

        await RunAsync(FirstVersion, Preselected, "\n", Works);

        output.Should().Contain("The stack didn't start. Enter try again  f fail the release  q stop> ");
        repository.Changes.Should().ContainInOrder("start sha-002", "start sha-002", "stop");
        repository.Record.Stack!.Problem.Should().BeNull();
    }

    [Fact]
    public async Task AStackThatDoesNotStart_CanFailTheRelease()
    {
        repository.Starts.Enqueue(false);

        (await RunAsync(FirstVersion, Preselected, "f", "No database\n")).Should().Be(1);

        output.Should().NotContain("Sign in there");
        repository.LastBody.Should().Contain("No database");
        repository.Changes.Should().EndWith("give up 7");
    }

    [Fact]
    public async Task StoppingAtTheStack_RemovesIt_AndDecidesNothing()
    {
        repository.Stops = false;

        (await RunAsync(FirstVersion, Preselected, "q")).Should().Be(0);

        output.Should().Contain("The stack is still there: run scripts/release-stack.sh stop.\n").And.EndWith(Stopped);
        repository.Changes.Should().Equal($"open Release {Alpha2}", "start sha-002", "stop");
        repository.Record.Stack.Should().BeNull();
    }

    [Fact]
    public async Task ASignalAtTheStack_RemovesIt()
    {
        using var signal = new CancellationTokenSource();
        repository.OnStart = signal.Cancel;

        (await RunSignalledAsync(signal.Token, FirstVersion, Preselected)).Should().Be(Dispatched.SignalCode);

        repository.Changes.Should().EndWith("stop");
        output.Should().NotContain("The stack is still there");
    }

    [Fact]
    public async Task OfTwoKeys_TheMaintainerPicksOne()
    {
        Signers(
            "touch-id namespaces=\"git\" sk-ecdsa-sha2-nistp256@openssh.com AAAAtouch",
            "hardware namespaces=\"git\" sk-ssh-ed25519@openssh.com AAAAhard mira");
        Key("a_touch", "sk-ecdsa-sha2-nistp256@openssh.com AAAAtouch");
        Interrupted(Release() with { Stack = Passed });

        await RunAsync("1\n", Sign);

        output.Should().Contain("  1 touch-id (a_touch.pub)\n  2 hardware (id_hardware.pub)\nWhich key signs? ").And.Contain("signed with the touch-id key");
        repository.SignedWith!.Principal.Should().Be("touch-id");
    }

    [Fact]
    public async Task ASignatureThatFails_IsTriedAgain()
    {
        Interrupted(Release() with { Stack = Passed });
        repository.Signatures.Enqueue(false);

        await RunAsync(Sign, "\n");

        output.Should().Contain("Enter try again  q stop> ");
        repository.Changes.Should().Equal($"sign {Alpha2} {Sha(2)}", $"sign {Alpha2} {Sha(2)}", $"push {Alpha2}");
    }

    [Fact]
    public async Task StoppingBeforeTheSignature_PushesNothing()
    {
        Interrupted(Release() with { Stack = Passed });

        (await RunAsync("q")).Should().Be(0);

        repository.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task ASignatureTheWorkflowWouldRefuse_IsNeverPushed()
    {
        Interrupted(Release() with { Stack = Passed });
        repository.Accepts = false;

        (await RunAsync(Sign)).Should().Be(1);

        output.Should().EndWith("release-wizard: the release workflow would refuse that signature, so the tag was not pushed\n");
        repository.Changes.Should().Equal($"sign {Alpha2} {Sha(2)}", $"delete {Alpha2}");
    }

    [Fact]
    public async Task APushThatFails_StopsIt()
    {
        Interrupted(Release() with { Stack = Passed });
        repository.Pushes = false;

        (await RunAsync(Sign)).Should().Be(1);

        output.Should().EndWith($"release-wizard: {Alpha2} was not pushed\n");
    }

    [Fact]
    public async Task ImagesOverwrittenSinceTheLook_AreLookedAtAgain()
    {
        Interrupted(Release() with { Stack = Passed });
        repository.Digests = "api@sha256:2";

        await RunAsync(Works);

        repository.Changes.Should().Equal("start sha-002", "stop");
        repository.Record.Stack!.Digests.Should().Be("api@sha256:2");
        output.Should().Contain("The images at sha-002 are no longer the ones you looked at, so look again.\nStarting the images at sha-002");
    }

    private void Tagged(params Func<ReleaseRun?>[] runs)
    {
        Interrupted(Release());
        repository.Tags[Alpha2] = Sha(2);
        repository.Runs.Clear();
        foreach (var run in runs)
            repository.Runs.Enqueue(run);
    }

    private static ReleaseRun Run(string status, string conclusion, long id = 5) => new(id, status, conclusion, $"https://github.test/runs/{id}");

    [Fact]
    public async Task TheWorkflowsDraft_IsWaitedFor()
    {
        Tagged(
            () => null,
            () => throw new GitHubException("run list", "HTTP 502", unreachable: true),
            () => Run("in_progress", ""),
            () =>
            {
                repository.Draft(Alpha2);
                return Run("completed", "success");
            });

        var releasing = RunAsync(NoNote, Publish);
        await PollAsync(times: 3);

        (await releasing).Should().Be(0);
        output.Split("Waiting for the release workflow, which takes minutes.\n").Should().HaveCount(2);
    }

    [Fact]
    public async Task AnotherGitHubError_StopsTheWait()
    {
        Tagged(() => throw new GitHubException("run list", "HTTP 403", unreachable: false));

        (await RunAsync()).Should().Be(1);

        output.Should().EndWith("release-wizard: gh run list failed: HTTP 403\n");
    }

    [Fact]
    public async Task AFailedWorkflow_ShowsTheEndOfItsLog()
    {
        Tagged(() => Run("completed", "failure"));
        repository.FailedLog = string.Concat(Enumerable.Range(1, 21).Select(n => $"line {n}\n"));

        (await RunAsync()).Should().Be(1);

        output.Should().EndWith(
            "\nrelease-wizard: the release workflow failed (above); docs/releasing.md says what to do: https://github.test/runs/5\n")
            .And.Contain("line 2\nline 3\n").And.Contain("line 21\n").And.NotContain("line 1\n");
        repository.Records.Should().ContainSingle();
    }

    [Fact]
    public async Task AWorkflowWithoutADraft_StopsIt()
    {
        Tagged(() => Run("completed", "success"));

        (await RunAsync()).Should().Be(1);

        output.Should().EndWith($"release-wizard: the release workflow opened no draft of {Alpha2}: https://github.test/runs/5\n");
    }

    [Fact]
    public async Task ARunFromBeforeTheTag_CountsForNothing()
    {
        Interrupted(Release() with { Stack = Passed });
        repository.OpensDraft = false;
        repository.Runs.Clear();
        repository.Runs.Enqueue(() => Run("completed", "failure", 4));
        repository.Runs.Enqueue(() => Run("completed", "failure", 4));
        repository.Runs.Enqueue(() => Run("completed", "success", 5));

        var releasing = RunAsync(Sign);
        await PollAsync(times: 1);

        (await releasing).Should().Be(1);
        output.Should().EndWith("opened no draft of v1.0.0-alpha.2: https://github.test/runs/5\n");
        repository.Record.EarlierRun.Should().Be(4, "a run interrupted after the push must know it too");
    }

    [Fact]
    public async Task ARunFromBeforeTheTag_CountsForNothing_AfterAnInterruptionToo()
    {
        Interrupted(Release() with { EarlierRun = 4 });
        repository.Tags[Alpha2] = Sha(2);
        repository.Runs.Clear();
        repository.Runs.Enqueue(() => Run("completed", "failure", 4));
        repository.Runs.Enqueue(() => Run("completed", "success", 5));

        var releasing = RunAsync();
        await PollAsync(times: 1);

        (await releasing).Should().Be(1);

        output.Should().EndWith("opened no draft of v1.0.0-alpha.2: https://github.test/runs/5\n");
    }

    [Fact]
    public async Task AWorkflowThatTakesAnHour_IsNoLongerWaitedFor()
    {
        Tagged(() => Run("queued", ""));

        var releasing = RunAsync();
        await PollAsync(times: 360);

        (await releasing).Should().Be(1);

        output.Should().EndWith($"release-wizard: no draft of {Alpha2} yet: look at the Release workflow on GitHub, then run this again\n");
    }

    [Fact]
    public void TheWorkflow_IsLookedAtEveryTenSeconds() => Publication.Poll.Should().Be(TimeSpan.FromSeconds(10));

    private void Drafted(string tag = "v1.0.0-beta.1")
    {
        Interrupted(Release(tag));
        repository.Tags[tag] = Sha(2);
        repository.Draft(tag);
    }

    [Fact]
    public async Task TheConfigurationThatChanged_IsShown_AndTheNoteGoesAboveTheGeneratedNotes()
    {
        Drafted();
        repository.Configuration = "+ X=1";

        (await RunAsync("w", "Set `X`.\n\nThen restart.\n.\n", Publish)).Should().Be(0);

        output.Should().Contain($"What a self-hoster configures, as it changed since v1.0.0-alpha.1:\n\n+ X=1 v1.0.0-alpha.1..{Sha(2)}\n")
            .And.Contain("The note, in Markdown; a line with only a full stop ends it.\n> > > > ")
            .And.Contain("Above the generated notes:\n\n## Upgrade note\n\nSet `X`.\n\nThen restart.\n\n");
        repository.Notes.Should().Be("## Upgrade note\n\nSet `X`.\n\nThen restart.\n\n## What's Changed\n");
        repository.LastBody.Should().EndWith("- **Upgrade note:** \n\nSet `X`.\n\nThen restart.\n");
    }

    [Fact]
    public async Task AnEmptyNote_IsAskedForAgain()
    {
        Drafted();

        await RunAsync("w", ".\n \n.\nSet `X`.\n.\n", Publish);

        repository.Notes.Should().StartWith("## Upgrade note\n\nSet `X`.\n");
    }

    [Fact]
    public async Task TheNote_CanBeAnsweredAgain_BeforePublishing()
    {
        Drafted();

        await RunAsync("w", "Wrong\n.\n", "e", NoNote, Publish);

        repository.Notes.Should().Be("## What's Changed\n");
        repository.LastBody.Should().EndWith("- **Upgrade note:** none needed\n");
    }

    [Fact]
    public async Task WithoutAnAnswerOnTheNote_NothingIsPublished()
    {
        Drafted();

        (await RunAsync("q")).Should().Be(0);

        repository.Changes.Should().BeEmpty();
        repository.LastBody.Should().BeEmpty();
    }

    [Fact]
    public async Task StoppingBeforePublishing_KeepsTheNote()
    {
        Drafted();

        await RunAsync(NoNote, "q");

        repository.Changes.Should().BeEmpty();
        repository.Record.Note.Should().Be(new UpgradeNote(null));
    }

    [Fact]
    public async Task TheFirstRelease_HasNoConfigurationToCompare()
    {
        Drafted();
        repository.Published = null;

        await RunAsync(NoNote, Publish);

        output.Should().Contain("This is the first release, so there is nothing to upgrade from.\n").And.NotContain("What a self-hoster configures");
    }
}
