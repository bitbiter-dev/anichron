using Anichron.Testing.Files;
using Anichron.Testing.Time;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

/// <summary>A landing's turn beside <c>scripts/with-lock.sh land</c>, as <c>land.sh</c> of an older worktree calls it; every process is real.</summary>
public sealed class LandQueueBesideScriptTests : IAsyncLifetime
{
    private readonly ScratchDirectory scratch = new(Path.GetTempPath(), "land-queue-");
    private readonly BoundedRunner runner = new();
    private readonly StringWriter said = new() { NewLine = "\n" };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Log => Path.Combine(scratch.Path, "log");

    public async ValueTask InitializeAsync() => (await runner.RunAsync("git", ["init", "-q"], scratch.Path, Ct)).ExitCode.Should().Be(0);

    public async ValueTask DisposeAsync()
    {
        await runner.DisposeAsync();
        await said.DisposeAsync();
        scratch.Dispose();
    }

    private Task<int> LandAsync(Func<Task> work)
        => new LockQueue(
            MachineLock.Land,
            Path.Combine(scratch.Path, ".git"),
            new LockSeams(new ProcessTable(runner), _ => Task.FromResult(LabelReading.Ordinary), TimeProvider.System, said, () => false, "/repo"))
        {
            Poll = TimeSpan.FromMilliseconds(50),
        }.RunAsync(
            TurnKind.Short,
            "landing",
            async _ =>
            {
                await work();
                return 0;
            },
            Ct).WaitAsync(Timeline.DefaultSilenceLimit, Ct);

    private Task<ProcessResult> ShAsync(string script)
        => runner.RunAsync("sh", ["-c", $"export WITH_LOCK_POLL_SECONDS=0; {script}", "sh", RepositoryFile.Find("scripts/with-lock.sh")], scratch.Path, Ct);

    [Fact]
    public async Task TheScript_WaitsForALandingsTurn()
    {
        Task<ProcessResult>? script = null;

        await LandAsync(async () =>
        {
            script = ShAsync("\"$1\" land sh -c 'echo script >>log' 2>said");
            (await ShAsync("until [ -s said ]; do sleep 0.05; done; cat said")).StandardOutput.Should().MatchRegex("^with-lock: waiting for the land lock, behind 1, held by process [0-9]+: landing\n$");
            File.Exists(Log).Should().BeFalse();
            await File.WriteAllTextAsync(Log, "landing\n", Ct);
        });

        await script!;
        (await File.ReadAllTextAsync(Log, Ct)).Should().Be("landing\nscript\n");
    }

    [Fact]
    public async Task ALanding_WaitsForTheScriptsTurn()
    {
        (await ShAsync("mkfifo started release")).ExitCode.Should().Be(0);
        var script = ShAsync("\"$1\" land sh -c 'echo up >started; read -r _ <release; echo script >>log'");
        (await ShAsync("read -r line <started; echo \"$line\"")).StandardOutput.Should().Be("up\n");

        var landing = LandAsync(() => File.AppendAllTextAsync(Log, "landing\n", Ct));
        (await ShAsync("until [ \"$(ls .git/anichron-locks/land.queue | grep -c turn)\" = 1 ]; do sleep 0.05; done; echo go >release")).ExitCode.Should().Be(0);

        (await landing).Should().Be(0);
        await script;
        (await File.ReadAllTextAsync(Log, Ct)).Should().Be("script\nlanding\n");
    }
}
