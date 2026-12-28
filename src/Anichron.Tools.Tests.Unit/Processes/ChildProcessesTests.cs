using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class ChildProcessesTests
{
    [Fact]
    public void AnAnswersUserAndSystemTime_AreAddedUp()
        => ChildProcesses.Sum([61, 250_000, 2, 500_000, 7, 7]).Should().Be(TimeSpan.FromSeconds(63.75));

    [Fact]
    public void TheMicroseconds_AreTheirFieldsLowerHalf()
        => ChildProcesses.Sum([1, (9L << 32) + 500_000, 0, (9L << 32) + 250_000]).Should().Be(TimeSpan.FromSeconds(1.75));

    [Fact]
    public async Task TheProcessorTime_GrowsWithAChildThatWorked()
    {
        var before = ChildProcesses.ProcessorTime();

        await using var runner = new BoundedRunner();
        await runner.RunAsync(
            "sh", ["-c", "i=0; while [ $i -lt 100000 ]; do i=$((i+1)); done"], Path.GetTempPath(), TestContext.Current.CancellationToken);

        ChildProcesses.ProcessorTime().Should().BeGreaterThan(before);
    }
}
