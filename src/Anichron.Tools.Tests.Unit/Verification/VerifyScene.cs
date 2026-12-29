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

    public StringWriter Output { get; } = new() { NewLine = "\n" };

    public StringWriter Log { get; } = new() { NewLine = "\n" };

    /// <summary>Whether every write to <see cref="Log"/> fails from now on, as once the terminal is closed.</summary>
    public bool TerminalGone { get; set; }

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
            new ToolSeams(processes, Path.Combine(Checkout, directory), timeline.Clock, _ => null, Output, new Terminal(this)),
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
    {
        ct.ThrowIfCancellationRequested();
        var git = Path.Combine(repositories.Main, ".git");
        var locks = new[] { git, Path.Combine(git, "worktrees", "wt") }.Select(at => Path.Combine(at, "anichron-locks")).Where(Directory.Exists).ToList();
        var held = locks.SelectMany(at => Directory.EnumerateDirectories(at, "*.queue"))
            .Where(queue => Directory.EnumerateFileSystemEntries(queue).Any()).Select(Path.GetFileNameWithoutExtension);
        Holding.AddRange(locks.SelectMany(at => Directory.EnumerateFiles(at, "*.command", SearchOption.AllDirectories)).Select(File.ReadAllText));
        var line = string.Join(' ', [fileName, .. arguments]).Replace(Checkout, "<checkout>", StringComparison.Ordinal).Replace(Stack, "<stack>", StringComparison.Ordinal);
        Ran.Add($"[{string.Join(',', held)}] {Path.GetRelativePath(Checkout, directory)}: {line}");
        Environments.Add(environment);
        return Answers.TryGetValue(line, out var answer) || Answers.TryGetValue(fileName, out answer) ? answer() : ScriptedRunner.Ok("");
    }

    public static Func<ProcessResult> Missing => () => throw new Win32Exception(2);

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

        public async Task<int> StreamAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            IReadOnlyDictionary<string, string> environment,
            TextWriter output,
            CancellationToken ct)
        {
            var result = scene.Check(fileName, arguments, workingDirectory, environment, ct);
            await output.WriteAsync(result.StandardOutput.AsMemory(), ct);
            return result.ExitCode;
        }

        public Task<int> RunAttachedAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            IReadOnlyDictionary<string, string> environment,
            CancellationToken ct)
            => Task.FromResult(scene.Check(fileName, arguments, workingDirectory, environment, ct).ExitCode);

        public Task<int> RunUntilItStopsAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            IReadOnlyDictionary<string, string> environment,
            TextWriter? output,
            CancellationToken ct)
            => StreamAsync($"until it stops: {fileName}", arguments, workingDirectory, environment, output ?? TextWriter.Null, ct);
    }
}
