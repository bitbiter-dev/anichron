using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

/// <summary><see cref="GitCli"/>'s calls on origin: fetching and merging master, the remote branch and pushing.</summary>
public sealed class GitCliMasterTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private GitCli git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new GitCli(repositories.Runner, repositories.Worktree, log);
    }

    public async ValueTask DisposeAsync()
    {
        await repositories.DisposeAsync();
        await log.DisposeAsync();
    }

    private Task<string> GitAsync(params string[] arguments) => repositories.WorktreeGitAsync(arguments);

    private async Task<string> MergeMasterAsync()
    {
        (await git.FetchMasterAsync(Ct)).Should().BeTrue();
        (await git.MergeMasterAsync(Ct)).Should().BeTrue();
        return await git.HeadAsync(Ct);
    }

    private async Task<string> ConflictingMasterAsync()
    {
        await repositories.CommitAsync(repositories.Worktree, "shared.txt", "mine\n", "mine");
        await repositories.CommitAsync(repositories.Other, "shared.txt", "theirs\n", "theirs");
        await repositories.GitAsync(repositories.Other, "push", "-q", "origin", "HEAD:master");
        (await git.FetchMasterAsync(Ct)).Should().BeTrue();
        return await GitAsync("rev-parse", "HEAD");
    }

    [Fact]
    public async Task MergeMaster_MergesOriginMasterIn()
    {
        var merged = await MergeMasterAsync();

        (await GitAsync("rev-list", "--parents", "-n", "1", merged)).Split(' ').Should().HaveCount(3);
        (await GitAsync("rev-parse", "origin/master")).Should().Be(await repositories.GitAsync(repositories.Other, "rev-parse", "HEAD"));
    }

    [Fact]
    public async Task MergeMaster_AConflict_IsAbortedAndShown()
    {
        var before = await ConflictingMasterAsync();

        (await git.MergeMasterAsync(Ct)).Should().BeFalse();

        (await git.HeadAsync(Ct)).Should().Be(before);
        (await git.IsDirtyAsync([], Ct)).Should().BeFalse();
        log.ToString().Should().Contain("CONFLICT (content): Merge conflict in shared.txt");
    }

    [Fact]
    public async Task MergeMaster_ASignal_AbortsTheMerge()
    {
        using var signal = new CancellationTokenSource();
        var runner = new ScriptedRunner(call =>
        {
            if (!call.Arguments.Contains("--no-edit"))
                return ScriptedRunner.Ok("/repo\n");
            signal.Cancel();
            throw new OperationCanceledException(signal.Token);
        });

        await FluentActions.Awaiting(() => new GitCli(runner, "/repo", log).MergeMasterAsync(signal.Token)).Should().ThrowAsync<OperationCanceledException>();

        runner.Calls[^1].Line.Should().Be("git -c core.quotePath=false merge --abort");
    }

    [Fact]
    public async Task MergeMaster_ThatSucceeds_AbortsNothing()
    {
        var runner = new ScriptedRunner(_ => ScriptedRunner.Ok("/repo\n"));

        (await new GitCli(runner, "/repo", log).MergeMasterAsync(Ct)).Should().BeTrue();

        runner.Calls[^1].Line.Should().Be("git -c core.quotePath=false merge --quiet --no-edit origin/master");
    }

    private static async Task<T> PastTheLimitAsync<T>(TextWriter log, Func<GitCli, Task<T>> call)
    {
        await using var timeline = new Timeline();
        var ended = false;
        var runner = Substitute.For<IProcessRunner>();
        runner.RunAsync("git", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(started =>
        {
            if (started.ArgAt<IReadOnlyList<string>>(1).Contains("--show-toplevel"))
                return Task.FromResult(ScriptedRunner.Ok("/repo\n"));
            var never = new TaskCompletionSource<ProcessResult>();
            var ct = started.ArgAt<CancellationToken>(3);
            ct.Register(() => ended = never.TrySetCanceled(ct));
            return never.Task;
        });
        var calling = call(new GitCli(runner, "/repo", log, new CallLimit(TimeSpan.FromSeconds(600), timeline.Clock)));

        timeline.Clock.Advance(TimeSpan.FromSeconds(599));
        ended.Should().BeFalse();
        timeline.Clock.Advance(TimeSpan.FromSeconds(1));

        ended.Should().BeTrue();
        return await calling.WaitAsync(Timeline.DefaultSilenceLimit, Ct);
    }

    [Theory]
    [InlineData("fetch")]
    [InlineData("push")]
    [InlineData("prune")]
    public async Task ACallOnOriginPastItsLimit_IsEndedAndFails(string call)
    {
        (await PastTheLimitAsync(log, late => call switch
        {
            "fetch" => late.FetchMasterAsync(Ct),
            "push" => late.PushAsync("feature", Ct),
            _ => late.PruneAsync("/repo", Ct),
        })).Should().BeFalse();

        log.ToString().Should().Be($"git {(call == "prune" ? "fetch" : call)}: no answer within 600s\n");
    }

    [Fact]
    public async Task RemoteHead_PastItsLimit_Throws()
        => (await FluentActions.Awaiting(() => PastTheLimitAsync(log, late => late.RemoteHeadAsync("feature", Ct))).Should().ThrowAsync<GitException>())
            .Which.Message.Should().Be("git ls-remote failed: git ls-remote: no answer within 600s");

    [Fact]
    public async Task ASignalWithinTheLimit_IsNoFailureOfOrigin()
    {
        await using var timeline = new Timeline();
        var limited = new GitCli(new ScriptedRunner(_ => ScriptedRunner.Ok("")), "/repo", log, new CallLimit(TimeSpan.FromSeconds(600), timeline.Clock));

        await FluentActions.Awaiting(() => limited.PruneAsync("/repo", new CancellationToken(canceled: true))).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task FetchMaster_WithNoOrigin_FailsAndShowsWhy()
    {
        await GitAsync("remote", "set-url", "origin", Path.Combine(repositories.Main, "missing.git"));

        (await git.FetchMasterAsync(Ct)).Should().BeFalse();

        log.ToString().Should().Contain("missing.git");
    }

    [Fact]
    public async Task RemoteHead_IsThePushedSha() => (await git.RemoteHeadAsync("feature", Ct)).Should().Be(repositories.Head0);

    [Fact]
    public async Task RemoteHead_OfABranchNeverPushed_IsNull() => (await git.RemoteHeadAsync("other", Ct)).Should().BeNull();

    [Fact]
    public async Task RemoteHead_WithNoOrigin_Throws()
    {
        await GitAsync("remote", "set-url", "origin", Path.Combine(repositories.Main, "missing.git"));

        var act = () => git.RemoteHeadAsync("feature", Ct);

        await act.Should().ThrowAsync<GitException>();
    }

    [Fact]
    public async Task Push_PushesTheBranchAndSetsItsUpstream()
    {
        var merged = await MergeMasterAsync();

        (await git.PushAsync("feature", Ct)).Should().BeTrue();

        (await git.RemoteHeadAsync("feature", Ct)).Should().Be(merged);
        (await GitAsync("rev-parse", "--abbrev-ref", "feature@{upstream}")).Should().Be("origin/feature");
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task Push_ThatIsRejected_FailsAndShowsWhy()
    {
        await repositories.GitAsync(repositories.Other, "push", "-q", "origin", "HEAD:feature", "--force");

        (await git.PushAsync("feature", Ct)).Should().BeFalse();

        log.ToString().Should().Contain("rejected");
    }
}
