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
    public async Task RunAsync_WritesTheInputToTheProcess()
        => (await BoundedAsync(runner.RunAsync("cat", [], directory.FullName, "line one\nline two", TestContext.Current.CancellationToken)))
            .Should().Be(new ProcessResult(0, "line one\nline two", ""));

    [Fact]
    public async Task RunAsync_WithoutInput_GivesTheProcessAnEmptyInput()
        => (await ShAsync("cat; echo end")).StandardOutput.Should().Be("end\n");

    [Fact]
    public async Task StreamAsync_WritesBothOutputsAsTheyCome_AndGivesTheExitCode()
    {
        await using var output = new StringWriter();

        (await BoundedAsync(runner.StreamAsync("sh", ["-c", "echo out; sleep 0.1; echo err >&2; cat; exit 4"], directory.FullName, output, TestContext.Current.CancellationToken)))
            .Should().Be(4);
        output.ToString().Should().Be("out\nerr\n");
    }

    [Fact]
    public async Task StreamAsync_RunsInTheWorkingDirectory_AndReadsBeyondAPipesBuffer()
    {
        await using var output = new StringWriter();
        await File.WriteAllTextAsync(Path.Combine(directory.FullName, "probe"), "found", TestContext.Current.CancellationToken);

        await BoundedAsync(runner.StreamAsync("sh", ["-c", "cat probe; head -c 1000000 /dev/zero | tr '\\0' x"], directory.FullName, output, TestContext.Current.CancellationToken));

        output.ToString().Should().StartWith("foundxxx").And.HaveLength(1_000_005);
    }

    [Fact]
    public async Task StreamAsync_Cancelled_KillsTheProcessAndThrows()
    {
        await using var output = new StringWriter();
        using var stop = new CancellationTokenSource();
        var started = Path.Combine(directory.FullName, "started");
        (await ShAsync($"mkfifo '{started}'")).ExitCode.Should().Be(0);

        var running = runner.StreamAsync("sh", ["-c", $"echo up > '{started}'; exec sleep 1000"], directory.FullName, output, stop.Token);
        (await BoundedAsync(File.ReadAllTextAsync(started, TestContext.Current.CancellationToken))).Should().Be("up\n");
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
    }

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

    [Fact]
    public async Task StreamAsync_WaitsForOutputAChildWritesAfterTheProcessExits()
    {
        await using var output = new StringWriter();

        await BoundedAsync(runner.StreamAsync("sh", ["-c", "(sleep 0.2; echo late) & echo early"], directory.FullName, output, TestContext.Current.CancellationToken));

        output.ToString().Should().Be("early\nlate\n");
    }

    [Fact]
    public async Task StreamAsync_Cancelled_KillsTheProcessesChildrenToo()
    {
        await using var output = new StringWriter();
        using var stop = new CancellationTokenSource();
        var started = Path.Combine(directory.FullName, "started");
        (await ShAsync($"mkfifo '{started}'")).ExitCode.Should().Be(0);

        var running = runner.StreamAsync("sh", ["-c", $"sleep 1000 & echo $! > '{started}'; wait"], directory.FullName, output, stop.Token);
        var pid = (await BoundedAsync(File.ReadAllTextAsync(started, TestContext.Current.CancellationToken))).Trim();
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

            failure.Should().BeOfType<OperationCanceledException>("the child holding the output open is killed too, so the run ends");
        }
        finally
        {
            await ShAsync($"kill -9 {pid} 2>/dev/null || true");
        }
    }
}
