using Anichron.Testing.Time;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class ProcessRunnerTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("process-runner-");
    private readonly ProcessRunner runner = new();

    public void Dispose() => directory.Delete(recursive: true);

    private static Task<T> BoundedAsync<T>(Task<T> task)
        => task.WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

    private Task<ProcessResult> ShAsync(string script)
        => BoundedAsync(runner.RunAsync("sh", ["-c", script], directory.FullName, TestContext.Current.CancellationToken));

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
        => (await BoundedAsync(runner.RunAsync("printf", ["%s|", "a b", "c'd", "$HOME"], directory.FullName, TestContext.Current.CancellationToken)))
            .StandardOutput.Should().Be("a b|c'd|$HOME|");

    [Fact]
    public async Task RunAsync_ReadsOutputBeyondAPipesBuffer()
        => (await ShAsync("head -c 1000000 /dev/zero | tr '\\0' x; head -c 1000000 /dev/zero | tr '\\0' y >&2"))
            .Should().Match<ProcessResult>(result => result.StandardOutput.Length == 1_000_000 && result.StandardError.Length == 1_000_000);

    [Fact]
    public async Task RunAsync_Cancelled_KillsTheProcessAndItsChildrenAndThrows()
    {
        using var stop = new CancellationTokenSource();
        var started = Path.Combine(directory.FullName, "started");
        (await ShAsync($"mkfifo '{started}'")).ExitCode.Should().Be(0);

        var running = runner.RunAsync(
            "sh", ["-c", $"sleep 1000 >/dev/null 2>&1 & echo $! > '{started}'; wait"], directory.FullName, stop.Token);
        var child = Task.Run(() => File.ReadAllTextAsync(started, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        if (await BoundedAsync(Task.WhenAny(child, running)) != child)
        {
            await File.WriteAllTextAsync(started, "", TestContext.Current.CancellationToken);
            Assert.Fail("the process ended before its child started");
        }

        var pid = (await child).Trim();
        try
        {
            await stop.CancelAsync();
            Exception? failure = null;
            try
            {
                await BoundedAsync(running);
            }
            catch (OperationCanceledException e)
            {
                failure = e;
            }

            failure.Should().NotBeNull();
            (await ShAsync($"ps -o stat= -p {pid}")).StandardOutput.Trim().Should().BeOneOf(["", "Z"], "the child is killed with its parent");
        }
        finally
        {
            await ShAsync($"kill -9 {pid} 2>/dev/null || true");
        }
    }

    private Task<ProcessResult> ShellAsync(string script)
        => runner.RunAsync("sh", ["-c", script], directory.FullName, TestContext.Current.CancellationToken);

    private Task<int> AttachedAsync(string script, IReadOnlyDictionary<string, string> environment, CancellationToken ct)
        => runner.RunAttachedAsync("sh", ["-c", script], directory.FullName, environment, ct);

    [Fact]
    public async Task RunAttachedAsync_GivesTheExitCode()
        => (await AttachedAsync("exit 3", new Dictionary<string, string>(), TestContext.Current.CancellationToken))
            .Should().Be(3);

    [Fact]
    public async Task RunAttachedAsync_RunsInTheWorkingDirectoryWithTheEnvironmentOnTopOfItsOwn()
    {
        await AttachedAsync(
            "printf '%s|%s|%s' \"$PWD\" \"$PROBE\" \"$HOME\" > probe",
            new Dictionary<string, string> { ["PROBE"] = "a b" },
            TestContext.Current.CancellationToken);

        (await File.ReadAllTextAsync(Path.Combine(directory.FullName, "probe"), TestContext.Current.CancellationToken))
            .Should().Be($"{(await ShellAsync("pwd -P")).StandardOutput.TrimEnd()}|a b|{Environment.GetEnvironmentVariable("HOME")}");
    }

    [Fact]
    public async Task RunAttachedAsync_PassesEachArgumentAsIs()
    {
        await runner.RunAttachedAsync(
            "sh", ["-c", "printf '%s|' \"$@\" > probe", "sh", "a b", "c'd", "$HOME"], directory.FullName,
            new Dictionary<string, string>(), TestContext.Current.CancellationToken);

        (await File.ReadAllTextAsync(Path.Combine(directory.FullName, "probe"), TestContext.Current.CancellationToken))
            .Should().Be("a b|c'd|$HOME|");
    }

    [Fact]
    public async Task RunAttachedAsync_Cancelled_KillsTheProcessAndItsChildrenAndThrows()
    {
        using var stop = new CancellationTokenSource();
        var started = Path.Combine(directory.FullName, "started");
        (await ShellAsync($"mkfifo '{started}'")).ExitCode.Should().Be(0);

        var running = AttachedAsync(
            $"sleep 1000 >/dev/null 2>&1 & echo $! > '{started}'; wait", new Dictionary<string, string>(), stop.Token);
        var child = Task.Run(() => File.ReadAllTextAsync(started, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        if (await Task.WhenAny(child, running) != child)
        {
            await File.WriteAllTextAsync(started, "", TestContext.Current.CancellationToken);
            Assert.Fail("the process ended before its child started");
        }

        var pid = (await child).Trim();
        try
        {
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
            (await ShellAsync($"ps -o stat= -p {pid}")).StandardOutput.Trim().Should().BeOneOf(["", "Z"], "the child is killed with its parent");
        }
        finally
        {
            await ShellAsync($"kill -9 {pid} 2>/dev/null || true");
        }
    }
}
