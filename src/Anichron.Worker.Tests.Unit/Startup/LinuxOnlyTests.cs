using Anichron.Worker.Startup;

namespace Anichron.Worker.Tests.Unit.Startup;

public sealed class LinuxOnlyTests
{
    [Fact]
    public void Refusal_OnLinux_IsNone()
        => LinuxOnly.Refusal(onLinux: true).Should().BeNull();

    [Fact]
    public void Refusal_OffLinux_PointsToTheImage()
        => LinuxOnly.Refusal(onLinux: false).Should().Be(
            "The Worker runs only on Linux: it opens originals with Linux's open flags, statx and /proc. "
            + "Run its image instead: docs/development.md, \"Build the images\".");
}
