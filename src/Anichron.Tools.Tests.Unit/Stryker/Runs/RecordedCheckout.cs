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
internal sealed class RecordedCheckout(string root) : IRunGit, IAsyncDisposable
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

    /// <summary>Whether reading the machine fails.</summary>
    public bool MachineFails { get; set; }

    /// <summary>Whether git finds no repository.</summary>
    public bool NoRepository { get; set; }

    /// <summary>The fingerprint of any files, or <c>null</c> when git cannot take one.</summary>
    public string? Fingerprint { get; set; } = "f00d";

    /// <summary>The branch, or <c>null</c> on a detached HEAD.</summary>
    public string? Branch { get; set; } = "feature";

    /// <summary>What differs from the run's commit, or <c>null</c> when git cannot tell.</summary>
    public IReadOnlyList<string>? Uncommitted { get; set; } = [];

    /// <summary>The pathspecs of each read of <see cref="Uncommitted"/>, in order.</summary>
    public List<IReadOnlyList<string>> Compared { get; } = [];

    /// <summary>The pathspecs of each fingerprint taken, in order.</summary>
    public List<IReadOnlyList<string>> Fingerprinted { get; } = [];

    /// <summary>Whether the machine records each question on <see cref="Timeline"/>.</summary>
    public bool Watched { get; set; }

    public string CommonDirectory => common.Path;

    public string Text => Output.ToString().ReplaceLineEndings("\n");

    public string Said => Log.ToString().ReplaceLineEndings("\n");

    public IReadOnlyList<MutationRun> Runs => new RunStore(common.Path).Read().Runs;

    /// <summary>The one recorded run.</summary>
    public MutationRun Run => Runs.Should().ContainSingle().Subject;

    private ScriptedRunner Runner => field ??= new ScriptedRunner(Answer);

    public bool MachineAsked => Runner.Calls.Count > 0;

    public Task<string> CommonDirectoryAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return NoRepository ? throw new GitException("no repository") : Task.FromResult(common.Path);
    }

    public Task<string?> BranchAsync(CancellationToken ct) => Task.FromResult(Branch);

    public Task<string> HeadAsync(CancellationToken ct) => Task.FromResult("c0ffee");

    public Task<string> FingerprintAsync(IReadOnlyList<string> pathspecs, IReadOnlyList<string> appended, CancellationToken ct)
    {
        Fingerprinted.Add(pathspecs);
        return Task.FromResult(Fingerprint ?? throw new GitException("no files"));
    }

    public Task<IReadOnlyList<string>> ChangedAsync(string commit, IReadOnlyList<string> pathspecs, CancellationToken ct)
    {
        commit.Should().Be("c0ffee");
        Compared.Add(pathspecs);
        return Task.FromResult(Uncommitted ?? throw new GitException("no status"));
    }

    public RunRecorder Recorder(string stack)
        => new(
            stack,
            this,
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
        if (Watched)
            Timeline.Record(call.FileName);
        return call.FileName switch
        {
            "notifyutil" when MachineFails => throw new IOException("no answer"),
            "notifyutil" => ScriptedRunner.Ok($"com.apple.system.thermalpressurelevel {Thermal}\n"),
            "uptime" => ScriptedRunner.Ok("load averages: 2.50 2.00 1.50\n"),
            "pmset" => ScriptedRunner.Ok(" lowpowermode         1\n"),
            _ => throw new InvalidOperationException($"unexpected call: {call.Line}"),
        };
    }
}
