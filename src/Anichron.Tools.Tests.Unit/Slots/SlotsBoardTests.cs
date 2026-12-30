using Anichron.Tools.Processes;
using Anichron.Tools.Slots;
using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Slots;

public sealed class SlotsBoardTests
{
    private static DateTimeOffset Now => new(2030, 1, 2, 12, 0, 0, TimeSpan.Zero);

    private static string[] Lines(Ink ink, params LockState[] locks) => [.. SlotsBoard.Of(locks, Now, ink).Select(row => row.Lead + row.Text)];

    private static string[] Lines(params LockState[] locks) => Lines(new Ink(false), locks);

    private static Turn Waiting(string? directory, TimeSpan time, bool labelled = false)
        => new("7@start", TurnKind.Short, Now - time, labelled) { Directory = directory };

    private static Turn Holding(string? directory, TimeSpan time)
        => Waiting(directory, time + TimeSpan.FromHours(3)) with { Started = true, StartedAt = Now - time };

    [Fact]
    public void EachLock_ListsItsRunsUnderIt_InAlignedColumns()
    {
        Lines(
            new LockState(HeavyLock.Of(2), [new QueuedRun("verify e2e", Holding("/repo/.claude/worktrees/12-long-name/src", TimeSpan.FromSeconds(185)), true)]),
            new LockState(
                new MachineLock("light", 1),
                [
                    new QueuedRun("verify build", Holding("/repo/.claude/worktrees/34-a", TimeSpan.FromSeconds(4)), true),
                    new QueuedRun("verify format", Waiting("/repo", TimeSpan.FromSeconds(3599.6), labelled: true), false),
                    new QueuedRun("verify test", Waiting("/repo/.claude/worktrees/56-b", TimeSpan.FromMinutes(125)), false),
                ]),
            new LockState(MachineLock.Land, []))
            .Should().Equal(
                "HEAVY  1 of 2 in use, 0 waiting",
                "  ● verify e2e     12-long-name  for 3m 05s",
                "",
                "LIGHT  1 of 1 in use, 2 waiting",
                "  ● verify build   34-a          for 0m 04s",
                "  ○ verify format  /repo         waiting 59m 59s  skips-queue",
                "  ○ verify test    56-b          waiting 2h 05m",
                "",
                "LAND  0 of 1 in use, 0 waiting");
    }

    [Fact]
    public void ALanding_SaysItsStep_AndAWaitingOneItsWorktree()
        => Lines(new LockState(
            MachineLock.Land,
            [
                new QueuedRun("scripts/land.sh in /repo/.claude/worktrees/1-a", Holding("/repo/.claude/worktrees/1-a", TimeSpan.FromHours(1)) with { Step = "PR #7: waiting for CI" }, true),
                new QueuedRun("scripts/land.sh in /repo/.claude/worktrees/2-b", null, false),
            ]))
            .Should().Equal(
                "LAND  1 of 1 in use, 1 waiting",
                "  ● PR #7: waiting for CI  1-a  for 1h 00m",
                "  ○ scripts/land.sh        2-b");

    [Fact]
    public void TheRunnersQueue_IsListedAsItIsServed_HoldersFirst()
        => Lines(new LockState(
            new MachineLock("remote", 2),
            [
                new QueuedRun("mutation --all", null, false),
                new QueuedRun("later", Waiting(null, TimeSpan.FromSeconds(9)) with { Since = Now }, false),
                new QueuedRun("earlier", Waiting(null, TimeSpan.FromSeconds(7)) with { Since = Now.AddHours(-1) }, false),
                new QueuedRun("ui-mutation", Waiting(null, TimeSpan.FromSeconds(8), labelled: true), false),
                new QueuedRun("mutation", Holding("/r/.claude/worktrees/1-a", TimeSpan.FromSeconds(9)) with { Since = Now.AddHours(1) }, true),
            ]).AsServed(Now))
            .Should().Equal(
                "REMOTE  1 of 2 in use, 4 waiting",
                "  ● mutation        1-a  for 0m 09s",
                "  ○ ui-mutation          waiting 0m 08s  skips-queue",
                "  ○ earlier              waiting 0m 07s",
                "  ○ later                waiting 0m 09s",
                "  ○ mutation --all");

    [Fact]
    public void AHolderFromAnOlderWorktree_SaysWhenItArrived()
        => Lines(new LockState(HeavyLock.Of(1), [new QueuedRun("dotnet test", Waiting(null, TimeSpan.FromMinutes(1)), true)]))
            .Should().Equal("HEAVY  1 of 1 in use, 0 waiting", "  ● dotnet test    arrived 1m 00s ago");

    [Fact]
    public void ARunBetweenTwoSteps_IsListedWithItsWorktree_AndCountedApart()
        => Lines(new LockState(
            HeavyLock.Of(1),
            [
                new QueuedRun("", Waiting("/r/.claude/worktrees/16-low", TimeSpan.FromHours(2)), false) { Kept = true },
                new QueuedRun("verify e2e", Waiting("/r/.claude/worktrees/27-burst", TimeSpan.FromSeconds(61)), false),
            ]))
            .Should().Equal(
                "HEAVY  0 of 1 in use, 1 kept, 1 waiting",
                "  ◌ kept between two steps  16-low",
                "  ○ verify e2e              27-burst  waiting 1m 01s");

    [Fact]
    public void ALongCommand_IsCut_WithoutItsScriptsDirectory_WhichNamesTheWorktree()
    {
        var command = $"/repo/.claude/worktrees/3-c/scripts/stryker-sweep.sh --project {new string('x', 33)}";

        Lines(new LockState(HeavyLock.Of(2), [new QueuedRun(command, null, true), new QueuedRun($"{command}y", null, true)]))
            .Should().Equal(
                "HEAVY  2 of 2 in use, 0 waiting",
                $"  ● stryker-sweep.sh --project {new string('x', 33)}  3-c",
                $"  ● stryker-sweep.sh --project {new string('x', 32)}…  3-c");
    }

    [Fact]
    public void OnATerminal_LocksAreStrong_HoldersGreen_AndTheOthersDim()
        => Lines(new Ink(true), new LockState(HeavyLock.Of(1), [new QueuedRun("a", null, true), new QueuedRun("", null, false) { Kept = true }, new QueuedRun("b", null, false)]))
            .Should().Equal("\u001b[1mHEAVY\u001b[0m  1 of 1 in use, 1 kept, 1 waiting", "  \u001b[32m●\u001b[0m a", "  \u001b[2m◌\u001b[0m kept between two steps", "  \u001b[2m○\u001b[0m b");
}
