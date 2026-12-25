using Anichron.Worker.Startup;

namespace Anichron.Worker.Tests.Unit.Startup;

public sealed class StartRefusalTests
{
    [Fact]
    public void For_OnLinuxAsAnotherUserThanRoot_IsNone()
        => StartRefusal.For(onLinux: true, () => 1654).Should().BeNull();

    [Fact]
    public void For_OnLinuxAsRoot_NamesTheSetting()
        => StartRefusal.For(onLinux: true, () => 0).Should().Contain("WORKER_RUN_AS");

    [Fact]
    public void For_OffLinux_RefusesWithoutReadingTheUid()
        => StartRefusal.For(onLinux: false, () => throw new EntryPointNotFoundException())
            .Should().StartWith("The Worker runs only on Linux");
}
