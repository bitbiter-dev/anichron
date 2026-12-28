using Anichron.Tools.Stryker.Runs;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

public sealed class RunGitPortTests : IAsyncDisposable
{
    private readonly ScratchDirectory checkout = new(Path.GetTempPath(), "run-git-");
    private readonly BoundedRunner runner = new();
    private readonly RunGitPort git;

    public RunGitPortTests() => git = new RunGitPort(new GitCli(runner, checkout.Path, TextWriter.Null));

    public async ValueTask DisposeAsync()
    {
        await runner.DisposeAsync();
        checkout.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<string> GitAsync(params string[] arguments)
    {
        var result = await runner.RunAsync("git", ["-c", "maintenance.auto=false", "-c", "user.name=mira", "-c", "user.email=mira@example.com", .. arguments], checkout.Path, Ct);
        result.ExitCode.Should().Be(0, result.StandardError);
        return result.StandardOutput.TrimEnd();
    }

    [Fact]
    public async Task ItAnswersFromTheCheckout()
    {
        await GitAsync("init", "-q", "-b", "feature");
        await File.WriteAllTextAsync(Path.Combine(checkout.Path, "b.txt"), "b", Ct);
        await GitAsync("add", "b.txt");
        await GitAsync("commit", "-q", "-m", "first");
        File.Delete(Path.Combine(checkout.Path, "b.txt"));
        await File.WriteAllTextAsync(Path.Combine(checkout.Path, "a.txt"), "a", Ct);

        (await git.BranchAsync(Ct)).Should().Be("feature");
        (await git.HeadAsync(Ct)).Should().Be(await GitAsync("rev-parse", "HEAD"));
        (await git.ChangedAsync("HEAD", ["a.txt", "b.txt"], Ct)).Should().Equal("a.txt", "b.txt");
        (await git.CommonDirectoryAsync(Ct)).Should().Be(await GitAsync("rev-parse", "--absolute-git-dir"));
        (await git.FingerprintAsync(["a.txt"], [], Ct)).Should().NotBe(await git.FingerprintAsync(["none"], [], Ct));
        (await git.FingerprintAsync(["a.txt"], [], Ct)).Should().NotBe(await git.FingerprintAsync(["a.txt"], ["line"], Ct));
    }
}
