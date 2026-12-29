using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class LightLockTests
{
    private static Task<MachineLock> LockAsync(ProcessResult config)
        => LightLock.LockAsync(
            new GitCli(
                new ScriptedRunner(call => call.Arguments.Contains("anichron.lightSlots") ? config : ScriptedRunner.Ok("/repo\n")),
                "/repo",
                TextWriter.Null),
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task ACloneWithoutTheSetting_HasOneSlot()
        => (await LockAsync(new ProcessResult(1, "", ""))).Should().Be(new MachineLock("light", 1) { Poll = TimeSpan.FromSeconds(1) });

    [Fact]
    public async Task AClonesSetting_IsItsNumberOfSlots()
        => (await LockAsync(ScriptedRunner.Ok("3\n"))).Should().Be(new MachineLock("light", 3) { Poll = TimeSpan.FromSeconds(1) });

    [Fact]
    public async Task ASettingThatIsNoNumberOfSlots_StopsTheRun()
        => (await FluentActions.Awaiting(() => LockAsync(ScriptedRunner.Ok("0\n"))).Should().ThrowAsync<ToolStopException>())
            .WithMessage("anichron.lightSlots in the git config is \"0\", not a whole number of at least 1");
}
