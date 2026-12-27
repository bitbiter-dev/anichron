using Anichron.Testing.Time;
using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

public sealed class RunRecorderTests : IAsyncDisposable
{
    private static readonly RecordedStep step = new("App", MutationStep.Mutation, new PhaseMarkers("build", [("testing", "mutants")]))
    {
        Files = ["src/App/Foo.cs"],
        Inputs = () => ["src/App"],
        Compared = () => ["src/App", "src/Other"],
        Results = () => () => [new FileResult("src/App/Foo.cs", 1, 0, 0, 0, 0, 2)],
    };

    private readonly RecordedCheckout checkout = new("/repo");
    private readonly RunRecorder recorder;

    public RunRecorderTests() => recorder = checkout.Recorder(MutationRun.Backend);

    public ValueTask DisposeAsync() => checkout.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private void Pass(double seconds) => checkout.Timeline.Clock.Advance(TimeSpan.FromSeconds(seconds));

    private Task<int> RunAsync(Func<TextWriter?, Task<int>> command) => RunAsync(step, command);

    private Task<int> RunAsync(RecordedStep recorded, Func<TextWriter?, Task<int>> command)
        => recorder.RunAsync(() => recorder.StepAsync(recorded, command, Ct), Ct);

    private async Task<int> TestsMutantsAsync(TextWriter? output)
    {
        Pass(4);
        await output!.WriteAsync("testing\n".AsMemory(), Ct);
        Pass(6);
        checkout.ProcessorTime += TimeSpan.FromSeconds(30.04);
        return 3;
    }

    [Fact]
    public async Task ARun_IsRecordedWithWhatItRanAndWhereItsTimeWent()
    {
        var started = checkout.Timeline.Clock.GetUtcNow();
        checkout.ProcessorTime = TimeSpan.FromSeconds(100);

        (await RunAsync(TestsMutantsAsync)).Should().Be(3);

        var run = checkout.Run;
        run.Should().BeEquivalentTo(
            new MutationRun(MutationRun.Backend, started, "feature", "c0ffee", "low", 10, 3, []), options => options.Excluding(actual => actual.Steps));
        run.Steps.Should().ContainSingle().Which.Should().BeEquivalentTo(new MutationStep(
            "App", MutationStep.Mutation, null, ["src/App/Foo.cs"], "f00d", [new Phase("build", 4), new Phase("mutants", 6)], 30, [], [new FileResult("src/App/Foo.cs", 1, 0, 0, 0, 0, 2)], 3, []));
        checkout.Said.Should().BeEmpty();
    }

    [Fact]
    public async Task WhatWasUncommittedWhenAStepStartedOrEnded_IsRecorded()
    {
        checkout.Uncommitted = ["src/App/B.cs", "src/App/C.cs"];

        await RunAsync(_ =>
        {
            checkout.Uncommitted = ["src/App/A.cs", "src/App/B.cs"];
            return Task.FromResult(0);
        });

        checkout.Run.Steps[0].Uncommitted.Should().Equal("src/App/A.cs", "src/App/B.cs", "src/App/C.cs");
    }

    [Fact]
    public async Task WhatWasUncommitted_IsReadAmongTheFilesTheStepCompares()
    {
        await RunAsync(_ => Task.FromResult(0));

        checkout.Compared.Should().HaveCount(2).And.AllSatisfy(pathspecs => pathspecs.Should().Equal("src/App", "src/Other"));
    }

    [Fact]
    public async Task AStepThatComparesNothing_RecordsNothingUncommitted()
    {
        await RunAsync(step with { Compared = null }, _ => Task.FromResult(0));

        checkout.Run.Steps[0].Uncommitted.Should().BeNull();
        checkout.Said.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatWasUncommitted_IsUnknownWhenGitCouldNotTellOnce(bool atStart)
    {
        IReadOnlyList<string>? known = ["src/App/A.cs"];
        checkout.Uncommitted = atStart ? null : known;

        (await RunAsync(_ =>
        {
            checkout.Uncommitted = atStart ? known : null;
            return Task.FromResult(0);
        })).Should().Be(0);

        checkout.Run.Steps[0].Uncommitted.Should().BeNull();
        checkout.Said.Should().Be("not recorded: no status\n");
    }

    [Fact]
    public async Task ItsOutput_IsShownAsItComes_ThenTheBreakdown()
    {
        await RunAsync(TestsMutantsAsync);

        checkout.Text.Should().Be(
            "testing\n== this run: 0m 10s\nApp mutation: 0m 10s (build 0m 04s, mutants 0m 06s), mutants tested: 1\nevery recorded run: scripts/mutation-runs.sh\n");
    }

    [Fact]
    public async Task TheMachine_IsReadThroughTheStep()
    {
        checkout.Watched = true;
        checkout.Thermal = 1;
        var interval = TimeSpan.FromSeconds(15);

        await RunAsync(async _ =>
        {
            await checkout.Timeline.ExpectAsync(new Called("pmset"), new TimerArmed(interval));
            Pass(15);
            await checkout.Timeline.ExpectAsync(new TimerFired(interval), new Called("notifyutil"), new Called("uptime"), new TimerArmed(interval));
            checkout.Thermal = 2;
            Pass(15);
            await checkout.Timeline.ExpectAsync(new TimerFired(interval), new Called("notifyutil"), new Called("uptime"), new TimerArmed(interval));
            return 0;
        });

        checkout.Run.Steps[0].Machine.Should().Equal(new MachineSample(15, "moderate", 2.5, null), new MachineSample(30, "heavy", 2.5, null));
    }

    [Fact]
    public async Task EachStep_IsSavedWhenItEnds()
    {
        await recorder.RunAsync(
            async () =>
            {
                await recorder.StepAsync(step, TestsMutantsAsync, Ct);
                checkout.Run.ExitCode.Should().BeNull();
                checkout.Run.Steps.Should().ContainSingle();
                checkout.Run.Seconds.Should().Be(10);
                return await recorder.StepAsync(step with { Project = "Other" }, TestsMutantsAsync, Ct);
            },
            Ct);

        checkout.Run.Steps.Select(recorded => recorded.Project).Should().Equal("App", "Other");
        checkout.Run.Seconds.Should().Be(20);
    }

    [Fact]
    public async Task AStoppedRun_IsRecordedWithTheTimeItHad_AndStaysStopped()
    {
        using var stop = new CancellationTokenSource();
        var run = () => recorder.RunAsync(
            () => recorder.StepAsync(
                step,
                async output =>
                {
                    Pass(4);
                    await output!.WriteAsync("testing\n".AsMemory(), Ct);
                    Pass(2);
                    await stop.CancelAsync();
                    return await Task.FromCanceled<int>(stop.Token);
                },
                stop.Token),
            stop.Token);

        await run.Should().ThrowAsync<OperationCanceledException>();
        checkout.Run.ExitCode.Should().BeNull();
        var recorded = checkout.Run.Steps.Should().ContainSingle().Subject;
        recorded.ExitCode.Should().BeNull();
        recorded.Phases.Should().Equal(new Phase("build", 4), new Phase("mutants", 2));
        checkout.Said.Should().BeEmpty();
    }

    [Fact]
    public async Task InCi_NothingIsRecordedAndTheCommandKeepsThisProcesssOutput()
    {
        checkout.Environment["CI"] = "true";

        (await RunAsync(output => Task.FromResult(output is null ? 5 : 0))).Should().Be(5);

        checkout.Runs.Should().BeEmpty();
        checkout.MachineAsked.Should().BeFalse();
        checkout.Text.Should().BeEmpty();
    }

    [Fact]
    public async Task AStepOutsideARun_IsNotRecorded()
    {
        (await recorder.StepAsync(step, output => Task.FromResult(output is null ? 5 : 0), Ct)).Should().Be(5);

        checkout.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task ARunThatCannotBeOpened_SaysSoAndRunsUnrecorded()
    {
        checkout.NoRepository = true;

        (await RunAsync(output => Task.FromResult(output is null ? 5 : 0))).Should().Be(5);

        checkout.Said.Should().Be("not recorded: no repository\n");
        checkout.Text.Should().BeEmpty();
    }

    [Fact]
    public async Task ARecordThatCannotBeWritten_IsSaid_AndTheRunsExitCodeStands()
    {
        await File.WriteAllTextAsync(Path.Combine(checkout.CommonDirectory, "anichron-mutation-runs"), "in the way", Ct);

        (await RunAsync(TestsMutantsAsync)).Should().Be(3);

        checkout.Said.Should().StartWith("not recorded: ");
        checkout.Text.Should().Contain("App mutation: 0m 10s");
    }

    [Fact]
    public async Task InputsOrResultsThatCannotBeRead_AreSaidAndLeftOut()
    {
        checkout.Fingerprint = null;

        (await RunAsync(step with { Results = () => () => throw new ToolStopException("report.json is not a Stryker report") }, TestsMutantsAsync)).Should().Be(3);

        checkout.Said.Should().Be("not recorded: no files\nnot recorded: report.json is not a Stryker report\n");
        checkout.Run.Steps.Should().ContainSingle().Which.Should().Match<MutationStep>(recorded => recorded.Inputs == null && recorded.Results.Count == 0 && recorded.ExitCode == 3);
    }

    [Fact]
    public async Task AMachineThatCannotBeRead_IsSaidAndLeftOut()
    {
        checkout.MachineFails = true;

        (await RunAsync(output =>
        {
            Pass(15);
            return TestsMutantsAsync(output);
        })).Should().Be(3);

        checkout.Said.Should().Be("not recorded: no answer\n");
        checkout.Run.Steps.Should().ContainSingle().Which.Machine.Should().BeEmpty();
    }

    [Fact]
    public async Task InputsThatChangeWhileTheStepWaitsOrRuns_AreLeftOut()
    {
        await RunAsync(output =>
        {
            checkout.Fingerprint = "beef";
            return TestsMutantsAsync(output);
        });

        checkout.Run.Steps.Should().ContainSingle().Which.Inputs.Should().BeNull();
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, null)]
    public async Task ARunTheToolStops_IsRecordedWithItsExitCode_UnlessASignalStoppedIt(bool signalled, int? exitCode)
    {
        using var stop = new CancellationTokenSource();
        var run = () => recorder.RunAsync(
            async () =>
            {
                if (signalled)
                    await stop.CancelAsync();
                throw new ToolStopException("refused", 2);
            },
            stop.Token);

        await run.Should().ThrowAsync<ToolStopException>();
        checkout.Run.ExitCode.Should().Be(exitCode);
    }

    [Fact]
    public async Task AnErrorWithoutAnExitCode_IsAFailureAndNoStop()
    {
        var run = () => RunAsync(_ => throw new IOException("no such program"));

        await run.Should().ThrowAsync<IOException>();
        checkout.Run.ExitCode.Should().Be(1);
        checkout.Run.Steps.Should().ContainSingle().Which.ExitCode.Should().Be(1);
    }

    [Fact]
    public async Task InputsOrResultsThatCannotBeListedBeforeTheStep_AreSaid_AndTheStepRuns()
    {
        var recorded = step with { Inputs = () => throw new IOException("no project"), Results = () => throw new IOException("no folder") };

        (await RunAsync(recorded, TestsMutantsAsync)).Should().Be(3);

        checkout.Said.Should().Be("not recorded: no project\nnot recorded: no folder\n");
        checkout.Run.Steps.Should().ContainSingle().Which.Should().Match<MutationStep>(ran => ran.Inputs == null && ran.Results.Count == 0 && ran.ExitCode == 3);
    }

    [Fact]
    public async Task AnInitialRunFailure_IsRecorded()
    {
        var failure = new InitialRunFailure(InitialRunFailure.TimeLimit, [], 42);

        await RunAsync(step with { InitialRunFailure = () => failure }, TestsMutantsAsync);

        checkout.Run.Steps.Should().ContainSingle().Which.InitialRunFailure.Should().BeEquivalentTo(failure);
    }

    [Fact]
    public async Task AnInitialRunFailureThatCannotBeRead_IsSaidAndLeftOut()
    {
        (await RunAsync(step with { InitialRunFailure = () => throw new IOException("no log") }, TestsMutantsAsync)).Should().Be(3);

        checkout.Said.Should().Be("not recorded: no log\n");
        checkout.Run.Steps.Should().ContainSingle().Which.Should().Match<MutationStep>(ran => ran.InitialRunFailure == null && ran.ExitCode == 3);
    }

    [Fact]
    public async Task ASignalBeforeTheFirstStep_StopsTheRun()
    {
        var run = () => recorder.RunAsync(() => Task.FromResult(0), new CancellationToken(canceled: true));

        await run.Should().ThrowAsync<OperationCanceledException>();
        checkout.Said.Should().BeEmpty();
    }
}
