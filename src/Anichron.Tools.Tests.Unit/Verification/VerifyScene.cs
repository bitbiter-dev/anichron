using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.Verification;
using System.ComponentModel;
using System.Text;

namespace Anichron.Tools.Tests.Unit.Verification;

/// <summary>The dispatched <c>verify</c> tool on a real checkout with real locks; the checks themselves are scripted.</summary>
internal sealed class VerifyScene : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly GitRepositories repositories;
    private readonly CheckProcesses processes;
    private readonly SaidLines said = new() { NewLine = "\n" };

    private VerifyScene(GitRepositories repositories)
    {
        this.repositories = repositories;
        processes = new CheckProcesses(this, repositories.Runner);
    }

    /// <summary>The checks' calls, each with its directory from the checkout and the locks it ran under.</summary>
    public List<string> Ran { get; } = [];

    /// <summary>The variables each check's process was given, in the order of <see cref="Ran"/>.</summary>
    public List<IReadOnlyDictionary<string, string>> Environments { get; } = [];

    /// <summary>What another run waiting for a check's lock reads it as, per check that held one.</summary>
    public List<string> Holding { get; } = [];

    /// <summary>What each program or command line does; any other passes and prints nothing.</summary>
    public Dictionary<string, Func<ProcessResult>> Answers { get; } = [];

    /// <summary>The checks, by command line, that run until the test ends them.</summary>
    private Dictionary<string, HeldCheck> Held { get; } = [];

    public StringWriter Output => said;

    public StringWriter Log { get; } = new() { NewLine = "\n" };

    /// <summary>Whether every write to <see cref="Log"/> fails from now on, as once the terminal is closed.</summary>
    public bool TerminalGone { get; set; }

    /// <summary>Whether whoever started the run has gone.</summary>
    public bool CallerGone { get; set; }

    public string Checkout => repositories.Worktree;

    /// <summary>The compose project of the checkout's E2E stack, <c>&lt;stack&gt;</c> in <see cref="Ran"/> and <see cref="Answers"/>.</summary>
    public string Stack => E2EStack.NameOf(Checkout);

    public string Records => Path.Combine(repositories.Main, ".git", "anichron-verification-runs");

    public TimeProvider Clock => timeline.Clock;

    private readonly CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

    /// <summary>What a check does when a signal ends the run.</summary>
    public Func<ProcessResult> Interrupted => () =>
    {
        stop.Cancel();
        throw new OperationCanceledException(stop.Token);
    };

    /// <summary>What a step does that no stop ends, when the terminal sends the signal to its process too.</summary>
    /// <param name="then">What the scene answers from then on.</param>
    public Func<ProcessResult> CutShort(Action then) => () =>
    {
        stop.Cancel();
        then();
        return new ProcessResult(Dispatched.SignalCode, "", "");
    };

    /// <summary>Has a check run until the test ends it.</summary>
    /// <param name="line">Its command line.</param>
    /// <param name="outlastsTheSignal">Whether a signal leaves it running.</param>
    public HeldCheck Hold(string line, bool outlastsTheSignal = false) => Held[line] = new HeldCheck { OutlastsTheSignal = outlastsTheSignal };

    /// <summary>Sends the run a signal.</summary>
    public Task SignalAsync() => stop.CancelAsync();

    /// <summary>Starts a whole run, which goes on while the test holds its checks.</summary>
    public Task<int> StartAsync() => Task.Run(() => VerifyAsync(), CancellationToken.None).WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

    /// <summary>Waits until the run has said a line, or returns at once if it has.</summary>
    /// <param name="start">What the line starts with.</param>
    public Task SaysAsync(string start) => said.UntilAsync(start).WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

    /// <summary>Moves the clock on, as a check that takes time does.</summary>
    /// <param name="seconds">How long.</param>
    public void Takes(double seconds) => timeline.Clock.Advance(TimeSpan.FromSeconds(seconds));

    public static async Task<VerifyScene> CreateAsync(string table)
    {
        var scene = new VerifyScene(await GitRepositories.CreateAsync());
        try
        {
            scene.repositories.Write(VerificationTable.File, table);
            await scene.repositories.GitAsync(scene.Checkout, "add", "-A");
            await scene.repositories.GitAsync(scene.Checkout, "commit", "-q", "-m", "table");
            await scene.repositories.GitAsync(scene.Checkout, "push", "-q", "origin", "HEAD:base");
            await scene.repositories.GitAsync(scene.Checkout, "update-ref", "refs/remotes/origin/master", "HEAD");
            return scene;
        }
        catch
        {
            await scene.DisposeAsync();
            throw;
        }
    }

    public void Write(string path, string content = "") => repositories.Write(path, content);

    public Task<string> GitAsync(params string[] arguments) => repositories.WorktreeGitAsync(arguments);

    public Task<int> VerifyAsync(params string[] arguments) => VerifyInAsync("", arguments);

    public Task<int> VerifyInAsync(string directory, params string[] arguments)
        => ToolCommand.RunAsync(
            ["verify", Checkout, .. arguments],
            new ToolSeams(processes, Path.Combine(Checkout, directory), timeline.Clock, _ => null, Output, new Terminal(this)) { CallerGone = () => CallerGone },
            () => Dispatched.SignalCode,
            stop.Token);

    public async ValueTask DisposeAsync()
    {
        stop.Dispose();
        await timeline.DisposeAsync();
        await repositories.DisposeAsync();
        await Output.DisposeAsync();
        await Log.DisposeAsync();
    }

    private ProcessResult Check(
        string fileName, IReadOnlyList<string> arguments, string directory, IReadOnlyDictionary<string, string> environment, CancellationToken ct)
        => Answer(fileName, Note(null, fileName, arguments, directory, environment, ct));

    private ProcessResult Answer(string fileName, string line)
        => Answers.TryGetValue(line, out var answer) || Answers.TryGetValue(fileName, out answer) ? answer() : ScriptedRunner.Ok("");

    /// <summary>Runs a check as it is held or answered.</summary>
    /// <param name="turn">What others read it as while it waits in a turn process, or <c>null</c> without one.</param>
    /// <param name="fileName">Its program.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="directory">Where it runs.</param>
    /// <param name="environment">The variables it was given.</param>
    /// <param name="output">Where its output goes.</param>
    /// <param name="ct">A signal.</param>
    private async Task<int> StreamAsync(
        string? turn,
        string fileName,
        IReadOnlyList<string> arguments,
        string directory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter output,
        CancellationToken ct)
    {
        var line = Note(turn, fileName, arguments, directory, environment, ct);
        if (Held.TryGetValue(line, out var held))
            return await held.RunAsync(output, ct);
        var result = Answer(fileName, line);
        await TextWriter.Synchronized(output).WriteAsync(result.StandardOutput.AsMemory(), CancellationToken.None);
        return result.ExitCode;
    }

    /// <summary>Notes a call; its command line.</summary>
    /// <param name="turn">What others read it as while it waits in a turn process, or <c>null</c> without one.</param>
    /// <param name="fileName">The program.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="directory">Where it runs.</param>
    /// <param name="environment">The variables it was given.</param>
    /// <param name="ct">A signal.</param>
    private string Note(
        string? turn, string fileName, IReadOnlyList<string> arguments, string directory, IReadOnlyDictionary<string, string> environment, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var git = Path.Combine(repositories.Main, ".git");
        var locks = new[] { git, Path.Combine(git, "worktrees", "wt") }.Select(at => Path.Combine(at, "anichron-locks")).Where(Directory.Exists).ToList();
        var held = locks.SelectMany(at => Directory.EnumerateDirectories(at, "*.queue"))
            .Where(queue => Directory.EnumerateFileSystemEntries(queue).Any()).Select(Path.GetFileNameWithoutExtension);
        Holding.AddRange(locks.SelectMany(at => Directory.EnumerateFiles(at, "*.command", SearchOption.AllDirectories)).Select(File.ReadAllText));
        var line = string.Join(' ', [fileName, .. arguments]).Replace(Checkout, "<checkout>", StringComparison.Ordinal).Replace(Stack, "<stack>", StringComparison.Ordinal);
        Ran.Add($"[{turn ?? string.Join(',', held)}] {Path.GetRelativePath(Checkout, directory)}: {line}");
        Environments.Add(environment);
        return line;
    }

    public static Func<ProcessResult> Missing => () => throw new Win32Exception(2);

    private sealed class SaidLines : StringWriter
    {
        private readonly Lock gate = new();
        private readonly List<string> lines = [];
        private readonly List<(string Start, TaskCompletionSource Reached)> awaited = [];

        public override void WriteLine(string? value)
        {
            base.WriteLine(value);
            lock (gate)
            {
                lines.Add(value ?? "");
                foreach (var (_, reached) in awaited.Where(wait => lines[^1].StartsWith(wait.Start, StringComparison.Ordinal)))
                    reached.TrySetResult();
            }
        }

        public Task UntilAsync(string start)
        {
            lock (gate)
            {
                if (lines.Exists(line => line.StartsWith(start, StringComparison.Ordinal)))
                    return Task.CompletedTask;
                var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                awaited.Add((start, reached));
                return reached.Task;
            }
        }
    }

    private sealed class Terminal(VerifyScene scene) : TextWriter
    {
        public override Encoding Encoding => scene.Log.Encoding;

        public override void Write(char value)
        {
            if (scene.TerminalGone)
                throw new IOException("Input/output error");
            scene.Log.Write(value);
        }
    }

    private sealed class CheckProcesses(VerifyScene scene, BoundedRunner real) : IProcessRunner
    {
        private static Dictionary<string, string> Unchanged => [];

        public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
            => fileName is "docker" or "gh"
                ? Task.FromResult(scene.Check(fileName, arguments, workingDirectory, Unchanged, ct))
                : real.RunAsync(fileName, arguments, workingDirectory, ct);

        public Task<ProcessResult> RunAsync(
            string fileName, IReadOnlyList<string> arguments, string workingDirectory, string standardInput, CancellationToken ct)
            => real.RunAsync(fileName, arguments, workingDirectory, standardInput, ct);

        public Task<int> StreamAsync(
            string fileName, IReadOnlyList<string> arguments, string workingDirectory, TextWriter output, CancellationToken ct)
            => StreamAsync(fileName, arguments, workingDirectory, Unchanged, output, ct);

        public Task<int> StreamAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            IReadOnlyDictionary<string, string> environment,
            TextWriter output,
            CancellationToken ct)
            => scene.StreamAsync(null, fileName, arguments, workingDirectory, environment, output, ct);

        public Task<int> RunAttachedAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            IReadOnlyDictionary<string, string> environment,
            CancellationToken ct)
            => Task.FromResult(scene.Check(fileName, arguments, workingDirectory, environment, ct).ExitCode);

        /// <summary>
        /// Runs a program that takes a signal itself. One in the <c>light-turn</c> tool is noted with what others read it as,
        /// <c>[light-turn verify lint]</c>, and says as the tool does that it cannot be started.
        /// </summary>
        /// <param name="fileName">The program.</param>
        /// <param name="arguments">Its arguments.</param>
        /// <param name="workingDirectory">Where it runs.</param>
        /// <param name="environment">The variables it is given.</param>
        /// <param name="output">Where its output goes.</param>
        /// <param name="ct">A signal.</param>
        public Task<int> RunUntilItStopsAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            IReadOnlyDictionary<string, string> environment,
            TextWriter? output,
            CancellationToken ct)
            => fileName == "dotnet" && arguments is [var dll, LightLock.Tool, var text, var command, ..] && dll == HeavyLockTests.Tools
                ? CommandStart.RunAsync(
                    command, output!, () => scene.StreamAsync($"{LightLock.Tool} {text}", command, [.. arguments.Skip(4)], workingDirectory, environment, output!, ct))
                : StreamAsync($"until it stops: {fileName}", arguments, workingDirectory, environment, output ?? TextWriter.Null, ct);
    }
}
