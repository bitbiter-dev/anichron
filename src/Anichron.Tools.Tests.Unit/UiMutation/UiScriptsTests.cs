using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

public sealed class UiScriptsTests
{
    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly UiPaths paths = new("/repo");
    private readonly UiScripts scripts;
    private string? fileName;
    private IReadOnlyList<string>? arguments;
    private string? directory;

    public UiScriptsTests() => scripts = new UiScripts(runner);

    private void Answers(string output, int exitCode = 0, string error = "")
        => runner.RunAsync(
                Arg.Do<string>(name => fileName = name),
                Arg.Do<IReadOnlyList<string>>(args => arguments = args),
                Arg.Do<string>(where => directory = where),
                Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(exitCode, output, error));

    [Fact]
    public async Task TheScopeCheck_RunsTheUisNodeOnTheFilesAndReadsWhatItLeavesOut()
    {
        Answers("src/app/View.tsx\nsrc/a.test.ts\n");

        (await scripts.OutOfScopeAsync(paths, ["src/a.ts", "src/app/View.tsx", "src/a.test.ts"], CancellationToken.None))
            .Should().Equal("src/app/View.tsx", "src/a.test.ts");
        fileName.Should().Be("pnpm");
        arguments.Should().Equal("exec", "node", "/repo/scripts/ui-mutation-scope.mjs", "src/a.ts", "src/app/View.tsx", "src/a.test.ts");
        directory.Should().Be("/repo/src/Anichron.UI");
    }

    [Fact]
    public async Task TheScopeCheckOfNoFile_RunsNothing()
    {
        (await scripts.OutOfScopeAsync(paths, [], CancellationToken.None)).Should().BeEmpty();

        runner.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task AScopeCheckThatCannotRun_Refuses()
    {
        Answers("", 1, "Cannot find module '@stryker-mutator/core'\n");

        await FluentActions.Awaiting(() => scripts.OutOfScopeAsync(paths, ["src/a.ts"], CancellationToken.None)).Should().ThrowAsync<ToolStopException>()
            .WithMessage("the scope check failed: Cannot find module '@stryker-mutator/core'");
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"tempDirName":"sandboxes"}""", "sandboxes")]
    [InlineData(/*lang=json,strict*/ """{"testRunner":"vitest"}""", ".stryker-tmp")]
    public async Task Stryker_ClearsTheSandboxesAndRunsUnderTheHeavyLock(string config, string sandboxes)
    {
        var root = new ScratchDirectory();
        try
        {
            var checkout = new UiPaths(root.Path);
            Directory.CreateDirectory(checkout.Ui);
            await File.WriteAllTextAsync(checkout.Config, config, TestContext.Current.CancellationToken);
            IReadOnlyDictionary<string, string>? environment = null;
            using var stop = new CancellationTokenSource();
            runner.RunAttachedAsync(
                    Arg.Do<string>(name => fileName = name),
                    Arg.Do<IReadOnlyList<string>>(args => arguments = args),
                    Arg.Do<string>(where => directory = where),
                    Arg.Do<IReadOnlyDictionary<string, string>>(variables => environment = variables),
                    stop.Token)
                .Returns(3);

            (await scripts.StrykerAsync(checkout, TurnKind.Short, ["--mutate", "src/a b.ts"], null, stop.Token)).Should().Be(3);

            fileName.Should().Be("dotnet");
            arguments.Should().Equal(
                HeavyLockTests.Tools, "heavy-turn", "short", "sh", "-c", "rm -rf \"$1\" && shift && exec \"$@\"", "sh", sandboxes, "pnpm", "exec", "stryker", "run", "--mutate", "src/a b.ts");
            directory.Should().Be(checkout.Ui);
            environment.Should().BeEmpty();
        }
        finally
        {
            root.Dispose();
        }
    }

    [Fact]
    public async Task StrykerWithAnOutput_StreamsItThereUnderTheHeavyLock()
    {
        var root = new ScratchDirectory();
        try
        {
            var checkout = new UiPaths(root.Path);
            Directory.CreateDirectory(checkout.Ui);
            await File.WriteAllTextAsync(checkout.Config, "{}", TestContext.Current.CancellationToken);
            await using var output = new StringWriter();
            TextWriter? streamedTo = null;
            using var stop = new CancellationTokenSource();
            runner.StreamAsync(
                    Arg.Do<string>(name => fileName = name),
                    Arg.Do<IReadOnlyList<string>>(args => arguments = args),
                    Arg.Do<string>(where => directory = where),
                    Arg.Is<IReadOnlyDictionary<string, string>>(variables => variables.Count == 0),
                    Arg.Do<TextWriter>(writer => streamedTo = writer),
                    stop.Token)
                .Returns(4);

            (await scripts.StrykerAsync(checkout, TurnKind.Sweep, ["--force"], output, stop.Token)).Should().Be(4);

            fileName.Should().Be("dotnet");
            arguments.Should().Equal(
                HeavyLockTests.Tools, "heavy-turn", "sweep", "sh", "-c", "rm -rf \"$1\" && shift && exec \"$@\"", "sh", ".stryker-tmp", "pnpm", "exec", "stryker", "run", "--force");
            directory.Should().Be(checkout.Ui);
            streamedTo.Should().BeSameAs(output);
            await runner.DidNotReceiveWithAnyArgs().RunAttachedAsync(default!, default!, default!, default!, TestContext.Current.CancellationToken);
        }
        finally
        {
            root.Dispose();
        }
    }
}
