using Anichron.Testing.Time;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

/// <summary>The time a branch's work began, kept by the real git.</summary>
public sealed class WorkPlaceTests : IAsyncLifetime
{
    private readonly Timeline timeline = new();
    private readonly StringWriter said = new() { NewLine = "\n" };
    private GitRepositories repositories = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTimeOffset Began => new(2026, 12, 29, 8, 30, 15, TimeSpan.Zero);

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        timeline.Clock.SetUtcNow(Began.AddMilliseconds(400));
    }

    public async ValueTask DisposeAsync()
    {
        await repositories.DisposeAsync();
        await timeline.DisposeAsync();
        await said.DisposeAsync();
    }

    private Task<DateTimeOffset?> SinceAsync(string? directory = null)
        => new WorkPlace(new GitCli(repositories.Runner, directory ?? repositories.Worktree, TextWriter.Null), timeline.Clock, said).SinceAsync(Ct);

    [Fact]
    public async Task TheFirstAsk_SetsTheTime_ToTheSecond_AndLaterOnesReadIt()
    {
        (await SinceAsync()).Should().Be(Began);
        timeline.Clock.Advance(TimeSpan.FromHours(2));

        (await SinceAsync()).Should().Be(Began);

        (await repositories.WorktreeGitAsync("config", "branch.feature.anichronSince")).Should().Be("2026-12-29T08:30:15Z");
        said.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task ARenamedBranch_KeepsItsTime_AndANewOneOfTheOldNameStartsAnew()
    {
        await SinceAsync();
        await repositories.WorktreeGitAsync("branch", "-m", "feat/7-renamed.again");
        timeline.Clock.Advance(TimeSpan.FromHours(2));

        (await SinceAsync()).Should().Be(Began);

        await repositories.WorktreeGitAsync("checkout", "-q", "-b", "feature");
        (await SinceAsync()).Should().Be(Began.AddHours(2));
    }

    [Fact]
    public async Task ADeletedBranch_TakesItsTimeWithIt()
    {
        await SinceAsync();
        await repositories.WorktreeGitAsync("checkout", "-q", "--detach");
        await repositories.WorktreeGitAsync("branch", "-q", "-D", "feature");
        timeline.Clock.Advance(TimeSpan.FromHours(2));
        await repositories.WorktreeGitAsync("checkout", "-q", "-b", "feature");

        (await SinceAsync()).Should().Be(Began.AddHours(2));
    }

    [Fact]
    public async Task MasterAndADetachedHead_HaveNoPlace_AndNoneIsWritten()
    {
        await repositories.WorktreeGitAsync("checkout", "-q", "--detach");

        (await SinceAsync()).Should().BeNull();
        (await SinceAsync(repositories.Main)).Should().BeNull();

        (await repositories.WorktreeGitAsync("config", "--list")).Should().NotContainEquivalentOf("anichronSince");
        said.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task AValueThatIsNoTime_IsReplaced()
    {
        await repositories.WorktreeGitAsync("config", "branch.feature.anichronSince", "yesterday");

        (await SinceAsync()).Should().Be(Began);
    }

    [Fact]
    public async Task ALockedConfig_LeavesTheRunWithoutAPlace_AndItSaysSo()
    {
        await File.WriteAllTextAsync(Path.Combine(repositories.Main, ".git", "config.lock"), "", Ct);

        (await SinceAsync()).Should().BeNull();

        said.ToString().Should().StartWith("the time this branch's work began could not be kept, so this run counts from its arrival: error: could not lock config file ");
    }
}
