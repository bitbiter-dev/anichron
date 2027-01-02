using Microsoft.Extensions.Time.Testing;
using System.Runtime.InteropServices;

namespace Anichron.Tools.Tests.Unit;

public sealed class StopSignalTests
{
    private readonly FakeTimeProvider clock = new();

    [Fact]
    public void TheFirstSignal_CancelsTheRunAndKeepsTheProcess()
    {
        using var stop = new CancellationTokenSource();
        var context = new PosixSignalContext(PosixSignal.SIGTERM);

        new StopSignal(stop, clock).Handle(context);

        stop.IsCancellationRequested.Should().BeTrue();
        context.Cancel.Should().BeTrue();
    }

    [Theory]
    [InlineData(999, true)]
    [InlineData(1000, false)]
    public void ASecondSignal_EndsTheProcess_UnlessItIsTheFirstPassedOn(int milliseconds, bool keepsTheProcess)
    {
        using var stop = new CancellationTokenSource();
        var signal = new StopSignal(stop, clock);
        signal.Handle(new PosixSignalContext(PosixSignal.SIGTERM));
        var second = new PosixSignalContext(PosixSignal.SIGINT) { Cancel = !keepsTheProcess };

        clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
        signal.Handle(second);

        second.Cancel.Should().Be(keepsTheProcess);
    }

    [Theory]
    [InlineData(PosixSignal.SIGINT, 130)]
    [InlineData(PosixSignal.SIGHUP, 129)]
    [InlineData(PosixSignal.SIGTERM, 143)]
    public void TheFirstSignal_GivesTheExitCodeItWouldEndTheProcessWith(PosixSignal first, int code)
    {
        using var stop = new CancellationTokenSource();
        var signal = new StopSignal(stop, clock);

        signal.Handle(new PosixSignalContext(first));
        signal.Handle(new PosixSignalContext(first == PosixSignal.SIGINT ? PosixSignal.SIGTERM : PosixSignal.SIGINT));

        signal.ExitCode.Should().Be(code);
    }
}
