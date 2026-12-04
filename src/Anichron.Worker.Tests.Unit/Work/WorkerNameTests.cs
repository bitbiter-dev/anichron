using Anichron.Worker.Settings;
using Anichron.Worker.Work;

namespace Anichron.Worker.Tests.Unit.Work;

public sealed class WorkerNameTests
{
    [Theory]
    [InlineData("", "*@server")]
    [InlineData("   ", "*@server")]
    [InlineData("mira", "mira@server")]
    [InlineData("all", "all@server")]
    public void Of_IsTheWorkersUserOrAStarThenItsHost(string user, string expected)
        => WorkerName.Of(new WorkerSettings { User = user }, "server").Should().Be(expected);
}
