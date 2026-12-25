using Anichron.Worker.Startup;

namespace Anichron.Worker.Tests.Unit.Startup;

public sealed class NotRootTests
{
    [Theory]
    [InlineData(1u)]
    [InlineData(1654u)]
    public void Refusal_AsAnotherUid_IsNone(uint userId)
        => NotRoot.Refusal(userId).Should().BeNull();

    [Fact]
    public void Refusal_AsUidZero_NamesTheSetting()
        => NotRoot.Refusal(0).Should().Be(
            "The Worker does not run as root, uid 0. Set WORKER_RUN_AS in src/.env to a uid:gid pair that may read the "
            + "originals, or leave it empty for the image's own user: docs/self-hosting.md, \"Storage\".");
}
