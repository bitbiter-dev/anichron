using Anichron.Tools.Stryker.Runs;
using Anichron.Tools.Tests.Unit.Processes;
using System.ComponentModel;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

public sealed class MachineTests : IDisposable
{
    private readonly ScratchDirectory queue = new(Path.GetTempPath(), "heavy-queue-");
    private readonly Dictionary<string, string> answers = [];
    private readonly ScriptedRunner runner;
    private readonly Machine machine;

    public MachineTests()
    {
        runner = new ScriptedRunner(call => answers.TryGetValue(call.Line, out var answer) ? ScriptedRunner.Ok(answer) : throw new Win32Exception(2));
        machine = new Machine(runner, queue.Path);
    }

    public void Dispose() => queue.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<MachineSample> SampleAsync() => machine.SampleAsync(TimeSpan.FromSeconds(30), Ct);

    private void Ticket(string name, int process) => File.CreateSymbolicLink(Path.Combine(queue.Path, name), $"{process}@start");

    [Theory]
    [InlineData(0, "nominal")]
    [InlineData(1, "moderate")]
    [InlineData(2, "heavy")]
    [InlineData(3, "trapping")]
    [InlineData(4, "sleeping")]
    [InlineData(5, null)]
    public async Task TheThermalPressure_IsNamedByItsLevel(int level, string? name)
    {
        answers["notifyutil -g com.apple.system.thermalpressurelevel"] = $"com.apple.system.thermalpressurelevel {level}\n";

        (await SampleAsync()).Thermal.Should().Be(name);
    }

    [Theory]
    [InlineData("12:00  up 3 days,  4:05, 2 users, load averages: 3.25 2.00 1.00\n")]
    [InlineData("12:00  up 3 days,  4:05, 2 users, load averages: 3,25 2,00 1,00\n")]
    [InlineData(" 12:00:00 up 3 days,  4:05,  2 users,  load average: 3.25, 2.00, 1.00\n")]
    public async Task TheLoad_IsTheLastMinutes(string uptime)
    {
        answers["uptime"] = uptime;

        (await SampleAsync()).Load.Should().Be(3.25);
    }

    [Theory]
    [InlineData("  31\n  32\n  33\n", 2)]
    [InlineData("  31\n  33\n", 1)]
    [InlineData("", 0)]
    public async Task TheOthers_AreTheLiveProcessesWithATicketBesideItsOwn(string live, int others)
    {
        Ticket("0000000007", 33);
        Ticket("0000000008", 31);
        Ticket("0000000009", 32);
        await File.WriteAllTextAsync(Path.Combine(queue.Path, "31.command"), "sleep 1", Ct);
        answers["ps -o pid= -p 31,32,33"] = live;

        (await SampleAsync()).Others.Should().Be(others);
    }

    [Fact]
    public async Task TicketsWhoseProcessesCannotBeRead_AreLeftOut()
    {
        Ticket("0000000007", 33);

        (await SampleAsync()).Others.Should().BeNull();
    }

    [Fact]
    public async Task TheSystemsCommands_RunOutsideTheCheckout()
    {
        await SampleAsync();
        await machine.PowerAsync(Ct);

        runner.Calls.Should().HaveCount(3).And.OnlyContain(call => call.WorkingDirectory == "/");
    }

    [Fact]
    public async Task AnEmptyQueue_HoldsNoOthers() => (await SampleAsync()).Others.Should().Be(0);

    [Fact]
    public async Task WhatThePlatformDoesNotOffer_IsLeftOut()
    {
        var elsewhere = new Machine(runner, Path.Combine(queue.Path, "missing"));

        (await elsewhere.SampleAsync(TimeSpan.FromSeconds(30), Ct)).Should().Be(new MachineSample(30, null, null, null));
        (await elsewhere.PowerAsync(Ct)).Should().BeNull();
    }

    [Theory]
    [InlineData(" lowpowermode         0", "automatic")]
    [InlineData(" lowpowermode         1", "low")]
    [InlineData(" powermode            2", "high")]
    [InlineData(" sleep                1", null)]
    public async Task ThePowerMode_IsNamed(string setting, string? name)
    {
        answers["pmset -g"] = $"Currently in use:\n standby              1\n{setting}\n displaysleep         2\n";

        (await machine.PowerAsync(Ct)).Should().Be(name);
    }
}
