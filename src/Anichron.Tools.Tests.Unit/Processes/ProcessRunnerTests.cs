using Anichron.Testing.Time;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class ProcessRunnerTests : IDisposable
{
    private readonly ScratchDirectory directory = new(Path.GetTempPath(), "process-runner-");
    private readonly ProcessRunner runner = new();

    public void Dispose() => directory.Dispose();

    private static Task<T> BoundedAsync<T>(Task<T> task)
        => task.WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

    private Task<ProcessResult> ShAsync(string script)
        => BoundedAsync(runner.RunAsync("sh", ["-c", script], directory.Path, TestContext.Current.CancellationToken));

    [Fact]
    public async Task RunAsync_GivesTheExitCodeAndBothOutputs()
        => (await ShAsync("echo out; echo err >&2; exit 3"))
            .Should().Be(new ProcessResult(3, "out\n", "err\n"));

    [Fact]
    public async Task RunAsync_RunsInTheWorkingDirectory()
    {
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "probe"), "found", TestContext.Current.CancellationToken);

        (await ShAsync("cat probe")).StandardOutput.Should().Be("found");
    }

    [Fact]
    public async Task RunAsync_PassesEachArgumentAsIs()
        => (await BoundedAsync(runner.RunAsync("printf", ["%s|", "a b", "c'd", "$HOME"], directory.Path, TestContext.Current.CancellationToken)))
            .StandardOutput.Should().Be("a b|c'd|$HOME|");

    [Fact]
    public async Task RunAsync_WritesTheInputToTheProcess()
        => (await BoundedAsync(runner.RunAsync("cat", [], directory.Path, "line one\nline two", TestContext.Current.CancellationToken)))
            .Should().Be(new ProcessResult(0, "line one\nline two", ""));

    [Fact]
    public async Task RunAsync_WithoutInput_GivesTheProcessAnEmptyInput()
        => (await ShAsync("cat; echo end")).StandardOutput.Should().Be("end\n");

    [Fact]
    public async Task StreamAsync_WritesBothOutputsAsTheyCome_AndGivesTheExitCode()
    {
        await using var output = new StringWriter();

        (await BoundedAsync(runner.StreamAsync("sh", ["-c", "echo out; sleep 0.1; echo err >&2; cat; exit 4"], directory.Path, output, TestContext.Current.CancellationToken)))
            .Should().Be(4);
        output.ToString().Should().Be("out\nerr\n");
    }

    [Fact]
    public async Task StreamAsync_GivesTheProcessTheEnvironmentOnTopOfItsOwn()
    {
        await using var output = new StringWriter();

        await BoundedAsync(runner.StreamAsync(
            "sh", ["-c", "echo \"$GREETING ${PATH:+and a path}\""], directory.Path, new Dictionary<string, string> { ["GREETING"] = "hello" }, output, TestContext.Current.CancellationToken));

        output.ToString().Should().Be("hello and a path\n");
    }

    [Fact]
    public async Task StreamAsync_RunsInTheWorkingDirectory_AndReadsBeyondAPipesBuffer()
    {
        await using var output = new StringWriter();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "probe"), "found", TestContext.Current.CancellationToken);

        await BoundedAsync(runner.StreamAsync("sh", ["-c", "cat probe; head -c 1000000 /dev/zero | tr '\\0' x"], directory.Path, output, TestContext.Current.CancellationToken));

        output.ToString().Should().StartWith("foundxxx").And.HaveLength(1_000_005);
    }

    [Fact]
    public async Task StreamAsync_Cancelled_KillsTheProcessAndThrows()
    {
        await using var output = new StringWriter();
        using var stop = new CancellationTokenSource();
        var started = Path.Combine(directory.Path, "started");
        (await ShAsync($"mkfifo '{started}'")).ExitCode.Should().Be(0);

        var running = runner.StreamAsync("sh", ["-c", $"echo up > '{started}'; exec sleep 1000"], directory.Path, output, stop.Token);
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
        var started = Path.Combine(directory.Path, "started");
        (await ShAsync($"mkfifo '{started}'")).ExitCode.Should().Be(0);

        var running = runner.RunAsync(
            "sh", ["-c", $"sleep 1000 >/dev/null 2>&1 & echo $! > '{started}'; wait"], directory.Path, stop.Token);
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

        await BoundedAsync(runner.StreamAsync("sh", ["-c", "(sleep 0.2; echo late) & echo early"], directory.Path, output, TestContext.Current.CancellationToken));

        output.ToString().Should().Be("early\nlate\n");
    }

    [Fact]
    public async Task StreamAsync_Cancelled_KillsTheProcessesChildrenToo()
    {
        await using var output = new StringWriter();
        using var stop = new CancellationTokenSource();
        var started = Path.Combine(directory.Path, "started");
        (await ShAsync($"mkfifo '{started}'")).ExitCode.Should().Be(0);

        var running = runner.StreamAsync("sh", ["-c", $"sleep 1000 & echo $! > '{started}'; wait"], directory.Path, output, stop.Token);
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

            failure.Should().BeOfType<OperationCanceledException>("the child holding the output open is killed too, so the run ends");
        }
        finally
        {
            await ShAsync($"kill -9 {pid} 2>/dev/null || true");
        }
    }

    private Task<int> AttachedAsync(string script, IReadOnlyDictionary<string, string> environment, CancellationToken ct)
        => runner.RunAttachedAsync("sh", ["-c", script], directory.Path, environment, ct);

    [Fact]
    public async Task RunAttachedAsync_GivesTheExitCode()
        => (await BoundedAsync(AttachedAsync("exit 3", new Dictionary<string, string>(), TestContext.Current.CancellationToken)))
            .Should().Be(3);

    [Fact]
    public async Task RunAttachedAsync_RunsInTheWorkingDirectoryWithTheEnvironmentOnTopOfItsOwn()
    {
        await BoundedAsync(AttachedAsync(
            "printf '%s|%s|%s' \"$PWD\" \"$PROBE\" \"$HOME\" > probe",
            new Dictionary<string, string> { ["PROBE"] = "a b" },
            TestContext.Current.CancellationToken));

        (await File.ReadAllTextAsync(Path.Combine(directory.Path, "probe"), TestContext.Current.CancellationToken))
            .Should().Be($"{(await ShAsync("pwd -P")).StandardOutput.TrimEnd()}|a b|{Environment.GetEnvironmentVariable("HOME")}");
    }

    [Fact]
    public async Task RunAttachedAsync_PassesEachArgumentAsIs()
    {
        await BoundedAsync(runner.RunAttachedAsync(
            "sh", ["-c", "printf '%s|' \"$@\" > probe", "sh", "a b", "c'd", "$HOME"], directory.Path,
            new Dictionary<string, string>(), TestContext.Current.CancellationToken));

        (await File.ReadAllTextAsync(Path.Combine(directory.Path, "probe"), TestContext.Current.CancellationToken))
            .Should().Be("a b|c'd|$HOME|");
    }

    [Fact]
    public async Task RunUntilItStopsAsync_GivesTheExitCode()
        => (await BoundedAsync(runner.RunUntilItStopsAsync("sh", ["-c", "exit 3"], directory.Path, new Dictionary<string, string>(), null, TestContext.Current.CancellationToken)))
            .Should().Be(3);

    [Fact]
    public async Task RunUntilItStopsAsync_WithAnOutput_WritesBothThere_WithTheEnvironment()
    {
        await using var output = new StringWriter();

        (await BoundedAsync(runner.RunUntilItStopsAsync(
            "sh", ["-c", "echo \"$GREETING\"; echo err >&2; cat; exit 4"], directory.Path, new Dictionary<string, string> { ["GREETING"] = "hello" }, output, TestContext.Current.CancellationToken)))
            .Should().Be(4);

        output.ToString().Split('\n').Should().BeEquivalentTo("hello", "err", "");
    }

    [Fact]
    public async Task RunUntilItStopsAsync_WithoutAnOutput_WritesWhereAnAttachedProcessDoes()
    {
        var ct = TestContext.Current.CancellationToken;
        var none = new Dictionary<string, string>();

        await BoundedAsync(runner.RunAttachedAsync("sh", ["-c", "ls -Li /dev/fd/2 > attached"], directory.Path, none, ct));
        await BoundedAsync(runner.RunUntilItStopsAsync("sh", ["-c", "ls -Li /dev/fd/2 > probe"], directory.Path, none, null, ct));

        var attached = await File.ReadAllTextAsync(Path.Combine(directory.Path, "attached"), ct);
        attached.Should().EndWith("/dev/fd/2\n");
        (await File.ReadAllTextAsync(Path.Combine(directory.Path, "probe"), ct)).Should().Be(attached, "both have this process's own error output");
    }

    [Fact]
    public async Task RunUntilItStopsAsync_WithoutAnOutput_HasTheEnvironmentToo()
    {
        await BoundedAsync(runner.RunUntilItStopsAsync(
            "sh", ["-c", "echo \"$GREETING\" > probe"], directory.Path, new Dictionary<string, string> { ["GREETING"] = "hello" }, null, TestContext.Current.CancellationToken));

        (await File.ReadAllTextAsync(Path.Combine(directory.Path, "probe"), TestContext.Current.CancellationToken)).Should().Be("hello\n");
    }

    [Fact]
    public async Task RunUntilItStopsAsync_Cancelled_LetsTheProcessCleanUpAndThrows()
    {
        using var stop = new CancellationTokenSource();
        var started = Path.Combine(directory.Path, "started");
        (await ShAsync($"mkfifo '{started}'")).ExitCode.Should().Be(0);

        var running = runner.RunUntilItStopsAsync(
            "sh", ["-c", "trap 'kill $!; echo done > cleaned; exit 0' TERM; sleep 1000 >/dev/null 2>&1 & echo up > started; wait"], directory.Path, new Dictionary<string, string>(), null, stop.Token);
        await BoundedAsync(File.ReadAllTextAsync(started, TestContext.Current.CancellationToken));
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
        (await File.ReadAllTextAsync(Path.Combine(directory.Path, "cleaned"), TestContext.Current.CancellationToken)).Should().Be("done\n");
    }

    [Fact]
    public async Task RunAttachedAsync_Cancelled_KillsTheProcessAndItsChildrenAndThrows()
    {
        using var stop = new CancellationTokenSource();
        var started = Path.Combine(directory.Path, "started");
        (await ShAsync($"mkfifo '{started}'")).ExitCode.Should().Be(0);

        var running = AttachedAsync(
            $"sleep 1000 >/dev/null 2>&1 & echo $! > '{started}'; wait", new Dictionary<string, string>(), stop.Token);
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
}
