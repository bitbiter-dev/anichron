using Anichron.Testing.Time;
using Anichron.Tools.Releasing;
using Anichron.Tools.Terminal;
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
    private const string Stopped = "\nStopped. Run scripts/release-wizard.sh again to go on from here.\n";

    private readonly ScratchDirectory home = new(Path.GetTempPath(), "release-");
    private readonly FakeRepository repository = new();
    private readonly Timeline timeline = new();
    private Ink ink = new(false);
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

    private ScriptedKeys scripted = new();

    private Task<int> RunAsync(params object[] keys) => RunSignalledAsync(timeline.Lifetime, keys);

    private async Task<int> RunSignalledAsync(CancellationToken signal, params object[] keys)
    {
        await using var writer = new StringWriter();
        scripted = new ScriptedKeys(keys);
        var seams = new ReleaseSeams(scripted, writer, repository, repository, repository, timeline.Clock, ink);
        var code = await Dispatched.RunAsync(
            "release-wizard", ct => Wizard.RunAsync(home.Path, seams, ct), writer, signal);
        output = writer.ToString().ReplaceLineEndings("\n");
        return code;
    }

    private void Interrupted(ReleaseRecord record) => repository.Records.Add(new RecordIssue(7, Url, record.Render()));

    private static ReleaseRecord Release(string tag = Alpha2, int commit = 2) => new(tag, Sha(commit), $"change {commit}");

    private static ScenarioPass ScenariosPassed => new(DateTimeOffset.UnixEpoch, "api@sha256:1");

    private static StackResult Passed => new(DateTimeOffset.UnixEpoch, null, "api@sha256:1");

    private static ReleaseRecord Looked() => Release() with { Scenarios = ScenariosPassed, Stack = Passed };

    [Fact]
    public async Task ARelease_GoesFromTheVersionToThePublishedRelease()
    {
        (await RunAsync(FirstVersion, Preselected, Works, Sign, NoNote, Publish)).Should().Be(0);

        repository.Changes.Should().Equal(
            $"open Release {Alpha2}", "scenarios sha-002", "start sha-002", "stop", $"sign {Alpha2} {Sha(2)}", $"push {Alpha2}", $"publish {Alpha2}", "close 7");
        repository.Notes.Should().Be("A dry run of the release path, not for use. Run `edge` until v1.0.0-beta.1.\n\n## What's Changed\n");
        repository.SignedWith.Should().Be(new SigningKey("hardware", Path.Combine(SshFolder, "id_hardware.pub")));
        output.Should().Be(
            $"""
              1 v1.0.0-alpha.2  another dry run of the release path, not for use
              2 v1.0.0-beta.1  the first beta
            Which version? Looking up which commits can be released.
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
            Which commit? [2] Your answers are kept in the release's issue: {Url}
            Checking whether {Alpha2} can be released:
              the commit is on master, CI passed, its images are published and the version is free
              every blocking hands-on check passed on the floor simulator
            Running the testbed's scenarios on the images sha-002. This takes a few minutes.
            Starting a test site from the images sha-002, as a self-hoster runs them. This takes a while.
            Sign in, open a day in June from the recent days, then one of its photos.
            If Safari doesn't keep you signed in, open the URL above in Chrome or Firefox.
            Did all of that work? y yes  n no, fail the release  q stop> y
            The test site is removed.
            Next, your hardware key signs {Alpha2} on 00000000 change 2.
            Pushing the tag starts the release and can't be undone.
            Plug in your security key.
            Enter sign and push  q stop> 
            Touch the key when it asks.
            Signed and pushed {Alpha2}.
            The files a self-hoster configures haven't changed since v1.0.0-alpha.1.
            Must a self-hoster do anything by hand to upgrade? w yes, write an upgrade note  n no  q stop> n
            The release notes start with this, above GitHub's list of changes:

            A dry run of the release path, not for use. Run `edge` until v1.0.0-beta.1.

            Enter publish {Alpha2}  e answer again  q stop> 
            Published {Alpha2}: https://github.test/{Alpha2}
            {Alpha2} is released, and its issue is closed.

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
            - **Testbed scenarios:** passed, 2026-03-01 10:05 UTC
            - **Stack check:** passed, 2026-03-01 10:05 UTC
            - **Upgrade note:** none needed

            """);
    }

    [Fact]
    public async Task ACommitsNumbers_AreLeftOutOfWhatTheMaintainerReads()
    {
        repository.Commits[1] = repository.Commits[1] with { Subject = "fix(api): Issue (#5) stays (#12, #13) (#34)" };

        await RunAsync(FirstVersion, Preselected, Works, Sign);

        output.Should().Contain("  2 c2 fix(api): Issue (#5) stays  (passed").And.Contain("on 00000000 fix(api): Issue (#5) stays.\n").And.NotContain("#34");
        repository.LastBody.Should().Contain($"{Sha(2)} fix(api): Issue (#5) stays (#12, #13) (#34)\n");
    }

    [Fact]
    public async Task OnATerminal_ErrorsAreRed_AndWarningsYellow()
    {
        ink = new Ink(true);
        repository.OpenIssues["alpha"] = [new(12, "Broken door")];
        repository.Starts.Enqueue(false);
        repository.Stops = false;
        repository.Signatures.Enqueue(false);

        await RunAsync(SecondVersion, "4\n", "fine\n", "fine\n", "\n", Works, Sign, "\n");

        output.Should().Contain("  \u001b[33malpha issues are still open:\u001b[0m\n    #12 Broken door\n")
            .And.Contain("  \u001b[33mnobody has finished the hands-on checks for this commit on the floor simulator (scripts/hands-on.sh)\u001b[0m\n")
            .And.Contain("\n\u001b[31mThe tag wasn't signed. Is your security key plugged in?\u001b[0m\n")
            .And.Contain("\u001b[31mThe test site isn't ready.\u001b[0m Enter try again")
            .And.Contain("\u001b[31mThe test site could not be removed. Remove it with scripts/release-stack.sh stop.\u001b[0m\n")
            .And.Contain("\u001b[33mPushing the tag starts the release and can't be undone.\u001b[0m\n");
    }

    [Fact]
    public async Task OnATerminal_WhatBlocksTheRelease_IsRed()
    {
        ink = new Ink(true);
        repository.Gate = null;

        await RunAsync(FirstVersion, Preselected);

        output.Should().Contain("  - \u001b[31mCI has not passed on the commit\u001b[0m\n");
    }

    [Fact]
    public async Task WithoutTheRuleset_ItRefuses()
    {
        repository.Rulesets.Clear();
        repository.Rulesets.Add(Protection with { Enforcement = "evaluate" });

        (await RunAsync(FirstVersion)).Should().Be(1);

        output.Should().Be("release-wizard: GitHub doesn't protect the release tags: no active ruleset lets only the repository's admins create, move and delete v* tags\n");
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
    public async Task AnOpenReleaseThisMachineCannotSign_Stops_BeforeTheChecks()
    {
        Signers("hardware namespaces=\"git\" sk-ssh-ed25519@openssh.com AAAAother mira");
        Interrupted(Release());

        (await RunAsync()).Should().Be(1);

        output.Should().EndWith($"release-wizard: this machine has none of the keys that may sign this commit: no key in its .github/release-signers has its .pub file in {SshFolder}. Close {Url} to give the release up\n")
            .And.NotContain("Checking whether");
        repository.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task WithoutACommitThisMachineCanSign_ItStops_BeforeTheIssueOpens()
    {
        Signers("hardware namespaces=\"git\" sk-ssh-ed25519@openssh.com AAAAother mira");

        (await RunAsync(FirstVersion)).Should().Be(1);

        output.Should().EndWith($"release-wizard: this machine can sign none of master's last commits: no key in its .github/release-signers has its .pub file in {SshFolder}\n");
        repository.Changes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("# none yet\n")]
    [InlineData(null)]
    public async Task ACommitThatListsNoKeyOfThisMachine_IsLeftOut(string? signers)
    {
        repository.Signers[Sha(2)] = signers;

        await RunAsync(FirstVersion, Preselected);

        output.Should().Contain($"Left out, as this machine can't sign them (no key in its .github/release-signers has its .pub file in {SshFolder}):\n  - c2 change 2\n  1 c1 change 1\n  2 c3 change 3  (passed on the floor simulator)\n")
            .And.Contain("Which commit? [2] ");
        repository.Record.Commit.Should().Be(Sha(3));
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
            Checking whether {Alpha2} can be released:
              - the commit is not on master
              - CI has not passed on the commit
              - GitHub already has a release {Alpha2}, though its tag doesn't exist: https://github.test/{Alpha2}
              - 1.0.0-alpha.2 is taken
            release-wizard: {Alpha2} can't be released yet (above). Solve that and run this again, or close {Url} to give it up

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

        output.Should().Contain("released:\n  - CI has not passed on").And.NotContain("Starting a test site");
    }

    [Fact]
    public async Task TheFirstBeta_NeedsNoOpenAlphaIssue()
    {
        await RunAsync(SecondVersion, Preselected);

        output.Should().Contain("version is free\n  no open alpha issue\n  every blocking");
        repository.LastBody.Should().Contain("- **No open `alpha` issue:** none was open\n");
    }

    [Fact]
    public async Task TheFirstBeta_IsRefused_WhileABlockingHandsOnCheckIsOpen()
    {
        repository.OpenChecks[Sha(2)] = "0 of 1 passed.\n";

        (await RunAsync(SecondVersion, Preselected)).Should().Be(1);

        output.Should().EndWith(
            $"""
            Checking whether v1.0.0-beta.1 can be released:
              - not every blocking hands-on check has passed on every device (below)

            0 of 1 passed.

            release-wizard: v1.0.0-beta.1 can't be released yet (above). Solve that and run this again, or close {Url} to give it up

            """);
        repository.Changes.Should().Equal("open Release v1.0.0-beta.1");
    }

    [Fact]
    public async Task AnotherRelease_NeedsNoHandsOnStatus()
    {
        repository.OpenChecks[Sha(2)] = "0 of 1 passed.\n";

        await RunAsync(FirstVersion, Preselected);

        output.Should().Contain("version is free\n").And.NotContain("blocking hands-on check has");
    }

    [Fact]
    public async Task OpenGateIssues_AreListed_AndTakeAReason_KeptInTheIssue()
    {
        repository.OpenIssues["alpha"] = [new(12, "Broken door"), new(13, "Loose hinge")];

        await RunAsync(SecondVersion, Preselected, " It can wait \n");

        output.Should().Contain(
            "  alpha issues are still open:\n    #12 Broken door\n    #13 Loose hinge\nYour answer is public, in the release's issue. Enter alone stops.\nWhy release anyway? ");
        repository.LastBody.Should().Contain("- **No open `alpha` issue:** released anyway: It can wait\n  - #12 Broken door\n  - #13 Loose hinge\n");
        repository.Changes.Should().ContainInOrder("scenarios sha-002", "start sha-002");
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
            .And.Contain("Did every upgrade from a beta keep what people made, as promised? y yes  n no  q stop> y\nAre all data-loss and privacy bugs fixed? y yes  n no  q stop> y\n");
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

        output.Should().Contain("  nobody has finished the hands-on checks for this commit on the floor simulator (scripts/hands-on.sh)\nYour answer is public, in the release's issue. Enter alone stops.\nWhy release anyway? ");
        repository.LastBody.Should().Contain("- **Floor simulator:** no finished report on this commit; released anyway: no simulator yet\n");
        repository.Changes.Should().ContainInOrder("scenarios sha-004", "start sha-004");
    }

    [Fact]
    public async Task AFloorReportWithAFindingOrAGap_ShowsBoth_AndTakesAReason()
    {
        repository.Floor[1] = new FloorReport(Sha(2), ["home.scroll"], ["session.a", "session.b"]);

        await RunAsync(FirstVersion, "2\n", "seen\n");

        output.Should().Contain("  hands-on checks on the floor simulator: a finding in home.scroll; no answer to session.a, session.b\n");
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
            Scenarios = ScenariosPassed,
            Stack = Passed,
        });

        (await RunAsync(Sign, NoNote, Publish)).Should().Be(0);

        output.Should().StartWith($"Going on with v1.0.0 on 00000000 change 4: {Url}\nChecking whether v1.0.0 can be released:\n")
            .And.Contain("#14 Slow start").And.NotContain("Why release anyway").And.NotContain("Did every upgrade");
        repository.Changes.Should().Equal($"sign v1.0.0 {Sha(4)}", "push v1.0.0", "publish v1.0.0", "close 7");
        repository.Notes.Should().Be("## What's Changed\n");
        output.Should().Contain("The release notes are GitHub's list of changes alone.\n");
    }

    [Fact]
    public async Task AnInterruptedRelease_StillStopsAtWhatCannotBeOverridden()
    {
        Interrupted(Looked());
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
        Interrupted(Looked() with { Note = new UpgradeNote(null) });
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

        output.Should().NotContain("by hand").And.NotContain("Checking").And.NotContain("Waiting");
        repository.Notes.Should().Be(
            "A dry run of the release path, not for use. Run `edge` until v1.0.0-beta.1.\n\n## Upgrade note\n\nSet `X`.\n\n## What's Changed\n");
        repository.Changes.Should().Equal($"publish {Alpha2}", "close 7");
    }

    [Fact]
    public async Task ScenariosThatDoNotPass_StopBeforeTheLook_AndRunAgainNextTime()
    {
        repository.ScenarioRuns.Enqueue(false);

        (await RunAsync(FirstVersion, Preselected)).Should().Be(1);

        output.Should().EndWith($"release-wizard: the testbed's scenarios didn't pass on the images sha-002 (above). Solve that and run this again, or close {Url} to give the release up\n");
        repository.Changes.Should().Equal($"open Release {Alpha2}", "scenarios sha-002");
        repository.LastBody.Should().Contain("- **Testbed scenarios:** not yet\n");

        repository.Changes.Clear();
        await RunAsync(Works);

        repository.Changes.Should().Equal("scenarios sha-002", "start sha-002", "stop");
    }

    [Fact]
    public async Task ScenariosThatPassed_RunAgainOnlyOnOtherImages()
    {
        Interrupted(Release() with { Scenarios = ScenariosPassed });

        await RunAsync(Works);

        repository.Changes.Should().Equal("start sha-002", "stop");

        repository.Changes.Clear();
        repository.Digests = "api@sha256:2";
        await RunAsync(Works);

        repository.Changes.Should().Equal("scenarios sha-002", "start sha-002", "stop");
        repository.Record.Scenarios!.Digests.Should().Be("api@sha256:2");
    }

    [Fact]
    public async Task AStackThatDoesNotWork_ClosesTheRelease_AndIsRemoved()
    {
        (await RunAsync(FirstVersion, Preselected, "n", "No photos\n")).Should().Be(1);

        output.Should().Contain("Your answer is public, in the release's issue.\nWhat is wrong? ")
            .And.EndWith($"release-wizard: the test site didn't pass, so {Url} is closed. The next run starts a new release\n");
        repository.Changes.Should().Equal($"open Release {Alpha2}", "scenarios sha-002", "start sha-002", "stop", "give up 7");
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

        output.Should().Contain("The test site isn't ready. Enter try again  f fail the release  q stop> ");
        repository.Changes.Should().ContainInOrder("start sha-002", "start sha-002", "stop");
        repository.Record.Stack!.Problem.Should().BeNull();
    }

    [Fact]
    public async Task AStackThatDoesNotStart_CanFailTheRelease()
    {
        repository.Starts.Enqueue(false);

        (await RunAsync(FirstVersion, Preselected, "f", "No database\n")).Should().Be(1);

        output.Should().NotContain("Sign in,");
        repository.LastBody.Should().Contain("No database");
        repository.Changes.Should().EndWith("give up 7");
    }

    [Fact]
    public async Task StoppingAtTheStack_RemovesIt_AndDecidesNothing()
    {
        repository.Stops = false;

        (await RunAsync(FirstVersion, Preselected, "q")).Should().Be(0);

        output.Should().Contain("The test site could not be removed. Remove it with scripts/release-stack.sh stop.\n").And.EndWith(Stopped);
        repository.Changes.Should().Equal($"open Release {Alpha2}", "scenarios sha-002", "start sha-002", "stop");
        repository.Record.Stack.Should().BeNull();
    }

    [Fact]
    public async Task ASignalAtTheStack_RemovesIt()
    {
        using var signal = new CancellationTokenSource();
        repository.OnStart = signal.Cancel;

        (await RunSignalledAsync(signal.Token, FirstVersion, Preselected)).Should().Be(Dispatched.SignalCode);

        repository.Changes.Should().EndWith("stop");
        output.Should().NotContain("could not be removed");
    }

    [Fact]
    public async Task OfTwoKeys_TheMaintainerPicksOne()
    {
        Signers(
            "touch-id namespaces=\"git\" sk-ecdsa-sha2-nistp256@openssh.com AAAAtouch",
            "hardware namespaces=\"git\" sk-ssh-ed25519@openssh.com AAAAhard mira");
        Key("a_touch", "sk-ecdsa-sha2-nistp256@openssh.com AAAAtouch");
        Interrupted(Looked());

        await RunAsync("1\n", Sign);

        output.Should().Contain("  1 touch-id (a_touch.pub)\n  2 hardware (id_hardware.pub)\nWhich key signs? ").And.Contain("your touch-id key signs");
        repository.SignedWith!.Principal.Should().Be("touch-id");
    }

    [Fact]
    public async Task ATouchIdKey_IsNeverAskedToBePluggedIn()
    {
        Signers("touch-id namespaces=\"git\" sk-ecdsa-sha2-nistp256@openssh.com AAAAtouch");
        Key("a_touch", "sk-ecdsa-sha2-nistp256@openssh.com AAAAtouch");
        Interrupted(Looked());
        repository.Signatures.Enqueue(false);

        await RunAsync(Sign, "\n");

        output.Should().Contain("\nThe tag wasn't signed.\nEnter try again").And.NotContain("Plug in").And.NotContain("plugged in");
    }

    [Fact]
    public async Task ASignatureThatFails_IsTriedAgain()
    {
        Interrupted(Looked());
        repository.Signatures.Enqueue(false);

        await RunAsync(Sign, "\n");

        output.Should().Contain("\nThe tag wasn't signed. Is your security key plugged in?\nEnter try again  q stop> ");
        repository.Changes.Should().Equal($"sign {Alpha2} {Sha(2)}", $"sign {Alpha2} {Sha(2)}", $"push {Alpha2}");
    }

    [Fact]
    public async Task StoppingBeforeTheSignature_PushesNothing()
    {
        Interrupted(Looked());

        (await RunAsync("q")).Should().Be(0);

        repository.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task ASignatureTheWorkflowWouldRefuse_IsNeverPushed()
    {
        Interrupted(Looked());
        repository.Accepts = false;

        (await RunAsync(Sign)).Should().Be(1);

        output.Should().EndWith("release-wizard: the release workflow would refuse that signature, so the tag was not pushed\n");
        repository.Changes.Should().Equal($"sign {Alpha2} {Sha(2)}", $"delete {Alpha2}");
    }

    [Fact]
    public async Task APushThatFails_StopsIt()
    {
        Interrupted(Looked());
        repository.Pushes = false;

        (await RunAsync(Sign)).Should().Be(1);

        output.Should().EndWith($"release-wizard: {Alpha2} was not pushed\n");
    }

    [Fact]
    public async Task ImagesOverwrittenSinceTheLook_AreLookedAtAgain()
    {
        Interrupted(Looked());
        repository.Digests = "api@sha256:2";

        await RunAsync(Works);

        repository.Changes.Should().Equal("scenarios sha-002", "start sha-002", "stop");
        repository.Record.Stack!.Digests.Should().Be("api@sha256:2");
        output.Should().Contain("The images at sha-002 are no longer the ones you looked at, so look again.\nStarting a test site from the images sha-002");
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
        output.Split("Waiting for the release workflow to publish the images and draft the release. This takes a few minutes.\n").Should().HaveCount(2);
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
        Interrupted(Looked());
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

        output.Should().Contain($"The files a self-hoster configures have changed since v1.0.0-alpha.1 (- old line, + new line):\n\n+ X=1 v1.0.0-alpha.1..{Sha(2)}\n")
            .And.Contain("Type the note in Markdown. A line with only a full stop ends it.\n> > > > ")
            .And.Contain("above GitHub's list of changes:\n\n## Upgrade note\n\nSet `X`.\n\nThen restart.\n\n");
        repository.Notes.Should().Be("## Upgrade note\n\nSet `X`.\n\nThen restart.\n\n## What's Changed\n");
        repository.LastBody.Should().EndWith("- **Upgrade note:** \n\nSet `X`.\n\nThen restart.\n");
    }

    [Fact]
    public async Task SigningAndWhatReachesOrigin_HaveTheTerminalToThemselves()
    {
        var lent = new List<bool>();
        repository.OnProgram = () => lent.Add(scripted.IsLent);

        await RunAsync(FirstVersion, Preselected, Works, Sign, NoNote, Publish);

        lent.Should().HaveCount(5, "it fetches master, the tags and the last release, signs and pushes").And.OnlyContain(isLent => isLent);
        scripted.IsLent.Should().BeFalse();
    }

    [Theory]
    [InlineData("Set `X`.\n\nThen restart.\n", ".\n")]
    [InlineData("Set `X`.\n\nThen restart.", "\n.\n")]
    [InlineData("Set `X`.\n\nThen restart.\n.", "\n")]
    [InlineData("Set `X`.\n\nThen restart.\n.\n", "\n")]
    [InlineData("Set `X`.\n\nThen restart.\n.\nNot this.\n.\n", "\n")]
    public async Task APastedNote_KeepsItsLines_AndEndsAtTheFirstFullStopAlone(string pasted, string typed)
    {
        Drafted();

        (await RunAsync("w", new ScriptedKeys.Paste(pasted), typed, Publish)).Should().Be(0);

        repository.Notes.Should().Be("## Upgrade note\n\nSet `X`.\n\nThen restart.\n\n## What's Changed\n");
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

        output.Should().Contain("This is the first release, so there is nothing to upgrade from.\n").And.NotContain("The files a self-hoster");
    }
}
