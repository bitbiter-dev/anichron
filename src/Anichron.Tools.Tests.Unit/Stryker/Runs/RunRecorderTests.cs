using Anichron.Testing.Time;
using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

public sealed class RunRecorderTests : IAsyncDisposable
{
    private static readonly RecordedStep step = new("App", MutationStep.Mutation, new PhaseMarkers("build", [("testing", "mutants")]))
    {
        Files = ["src/App/Foo.cs"],
        Inputs = ["src/App"],
        Results = () => [new FileResult("src/App/Foo.cs", 1, 0, 0, 0, 0, 2)],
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
            "App", MutationStep.Mutation, null, ["src/App/Foo.cs"], run.Steps[0].Inputs, [new Phase("build", 4), new Phase("mutants", 6)], 30, [], [new FileResult("src/App/Foo.cs", 1, 0, 0, 0, 0, 2)], 3));
        run.Steps[0].Inputs.Should().NotBeNull();
        checkout.Said.Should().BeEmpty();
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
        await stop.CancelAsync();

        var run = () => RunAsync(async output =>
        {
            Pass(4);
            await output!.WriteAsync("testing\n".AsMemory(), Ct);
            Pass(2);
            return await Task.FromCanceled<int>(stop.Token);
        });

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
        checkout.Asked.Should().BeEmpty();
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
        checkout.FailingGit = "--git-common-dir";

        (await RunAsync(output => Task.FromResult(output is null ? 5 : 0))).Should().Be(5);

        checkout.Said.Should().Be("not recorded: git rev-parse failed: fatal: made up\n");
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
        checkout.FailingGit = "ls-files";

        (await RunAsync(step with { Results = () => throw new ToolStopException("report.json is not a Stryker report") }, TestsMutantsAsync)).Should().Be(3);

        checkout.Said.Should().Be("not recorded: git ls-files failed: fatal: made up\nnot recorded: report.json is not a Stryker report\n");
        checkout.Run.Steps.Should().ContainSingle().Which.Should().Match<MutationStep>(recorded => recorded.Inputs == null && recorded.Results.Count == 0 && recorded.ExitCode == 3);
    }

    [Fact]
    public async Task ASignalBeforeTheFirstStep_StopsTheRun()
    {
        var run = () => recorder.RunAsync(() => Task.FromResult(0), new CancellationToken(canceled: true));

        await run.Should().ThrowAsync<OperationCanceledException>();
        checkout.Said.Should().BeEmpty();
    }
}
