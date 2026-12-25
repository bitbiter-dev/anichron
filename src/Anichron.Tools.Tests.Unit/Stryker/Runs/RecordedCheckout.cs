using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using Anichron.Tools.Stryker.Runs;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

/// <summary>
/// A checkout at <paramref name="root"/> whose runs are recorded: git and the machine give made-up answers, and the
/// time is <see cref="Timeline"/>'s.
/// </summary>
/// <param name="root">Its top level.</param>
internal sealed class RecordedCheckout(string root) : IAsyncDisposable
{
    private readonly ScratchDirectory common = new(Path.GetTempPath(), "common-git-");

    public Timeline Timeline { get; } = new();

    public StringWriter Output { get; } = new();

    public StringWriter Log { get; } = new();

    /// <summary>The environment variables that are set.</summary>
    public Dictionary<string, string> Environment { get; } = [];

    /// <summary>The processor time the run's processes have used so far.</summary>
    public TimeSpan ProcessorTime { get; set; }

    /// <summary>What the machine's thermal pressure is, by number.</summary>
    public int Thermal { get; set; }

    /// <summary>The git argument that fails.</summary>
    public string? FailingGit { get; set; }

    /// <summary>Whether git and the machine record each question on <see cref="Timeline"/>.</summary>
    public bool Watched { get; set; }

    public string CommonDirectory => common.Path;

    public string Text => Output.ToString().ReplaceLineEndings("\n");

    public string Said => Log.ToString().ReplaceLineEndings("\n");

    public IReadOnlyList<MutationRun> Runs => new RunStore(common.Path).Read().Runs;

    /// <summary>The one recorded run.</summary>
    public MutationRun Run => Runs.Should().ContainSingle().Subject;

    private ScriptedRunner Runner => field ??= new ScriptedRunner(Answer);

    public IReadOnlyList<string> Asked => [.. Runner.Calls.Select(call => call.Line)];

    public RunRecorder Recorder(string stack)
        => new(
            stack,
            new GitCli(Runner, root, TextWriter.Null),
            new ToolSeams(Runner, root, Timeline.Clock, name => Environment.GetValueOrDefault(name), Output, Log),
            () => ProcessorTime);

    public async ValueTask DisposeAsync()
    {
        common.Dispose();
        await Output.DisposeAsync();
        await Log.DisposeAsync();
        await Timeline.DisposeAsync();
    }

    private ProcessResult Answer(ScriptedRunner.Call call)
    {
        if (Watched && call.FileName != "git")
            Timeline.Record(call.FileName);
        return call.FileName switch
        {
            "git" when FailingGit is { } failing && call.Arguments.Contains(failing) => new ProcessResult(128, "", "fatal: made up\n"),
            "git" when call.Arguments.Contains("--show-toplevel") => ScriptedRunner.Ok($"{root}\n"),
            "git" when call.Arguments.Contains("--git-common-dir") => ScriptedRunner.Ok($"{common.Path}\n"),
            "git" when call.Arguments.Contains("symbolic-ref") => ScriptedRunner.Ok("feature\n"),
            "git" when call.Arguments.Contains("rev-parse") => ScriptedRunner.Ok("c0ffee\n"),
            "git" when call.Arguments.Contains("ls-files") => ScriptedRunner.Ok(""),
            "notifyutil" => ScriptedRunner.Ok($"com.apple.system.thermalpressurelevel {Thermal}\n"),
            "uptime" => ScriptedRunner.Ok("load averages: 2.50 2.00 1.50\n"),
            "pmset" => ScriptedRunner.Ok(" lowpowermode         1\n"),
            _ => throw new InvalidOperationException($"unexpected call: {call.Line}"),
        };
    }
}
