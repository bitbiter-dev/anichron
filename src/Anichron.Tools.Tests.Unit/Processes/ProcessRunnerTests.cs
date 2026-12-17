using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class ProcessRunnerTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("process-runner-");
    private readonly ProcessRunner runner = new();

    public void Dispose() => directory.Delete(recursive: true);

    private Task<ProcessResult> ShAsync(string script)
        => runner.RunAsync("sh", ["-c", script], directory.FullName, TestContext.Current.CancellationToken);

    [Fact]
    public async Task RunAsync_GivesTheExitCodeAndBothOutputs()
        => (await ShAsync("echo out; echo err >&2; exit 3"))
            .Should().Be(new ProcessResult(3, "out\n", "err\n"));

    [Fact]
    public async Task RunAsync_RunsInTheWorkingDirectory()
    {
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, "probe"), "found", TestContext.Current.CancellationToken);

        (await ShAsync("cat probe")).StandardOutput.Should().Be("found");
    }

    [Fact]
    public async Task RunAsync_PassesEachArgumentAsIs()
        => (await runner.RunAsync("printf", ["%s|", "a b", "c'd", "$HOME"], directory.FullName, TestContext.Current.CancellationToken))
            .StandardOutput.Should().Be("a b|c'd|$HOME|");

    [Fact]
    public async Task RunAsync_ReadsOutputBeyondAPipesBuffer()
        => (await ShAsync("head -c 1000000 /dev/zero | tr '\\0' x; head -c 1000000 /dev/zero | tr '\\0' y >&2"))
            .Should().Match<ProcessResult>(result => result.StandardOutput.Length == 1_000_000 && result.StandardError.Length == 1_000_000);

    [Fact]
    public async Task RunAsync_Cancelled_KillsTheProcessAndItsChildrenAndThrows()
    {
        using var stop = new CancellationTokenSource();
        var marker = Path.Combine(directory.FullName, "marker");
        var started = Path.Combine(directory.FullName, "started");
        (await ShAsync($"mkfifo '{started}'")).ExitCode.Should().Be(0);

        var running = runner.RunAsync(
            "sh", ["-c", $"(sleep 1; touch '{marker}') & echo up > '{started}'; wait"], directory.FullName, stop.Token);
        (await File.ReadAllTextAsync(started, TestContext.Current.CancellationToken)).Should().Be("up\n");
        await stop.CancelAsync();

        Exception? failure = null;
        try
        {
            await running;
        }
        catch (OperationCanceledException e)
        {
            failure = e;
        }

        failure.Should().NotBeNull();
        File.Exists(marker).Should().BeFalse("the child was killed with its parent, before it could touch the marker");
    }
}
